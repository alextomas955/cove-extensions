#!/usr/bin/env python3
"""Writes a studio, a performer or scenes straight into a Whisparr instance's own database.

The add route resolves a foreign id against the vendor's metadata service, which this harness does not
control, so an entity is written to the datastore instead.

Runs inside the container, as the app's own user.

Beyond what the caller names, only the columns the schema declares NOT NULL are written, so a column
added by a later build keeps the default that build chose.
"""

import argparse
import json
import sqlite3

# Where the image keeps its catalogue.
DATABASE = "/config/whisparr5.db"

# A scene is two rows: its catalogue entry, and the entry the instance monitors.
SCENE_METADATA_TABLE = "MovieMetadata"
SCENE_TABLE = "Movies"

# Declared NOT NULL on MovieMetadata and carrying no default.
SCENE_METADATA_REQUIRED = {
    "MetadataSource": 0,
    "Images": "[]",
    "OriginalLanguage": 1,
    "Status": 0,
    # In minutes. Zero makes sample detection fall back to a floor of seconds. A real runtime that the
    # fixture file is shorter than makes it hold the import as a sample.
    "Runtime": 0,
    "Recommendations": "[]",
    # The row's kind: 0 renders as a movie and 1 as a scene. The extension reads scene rows only.
    "ItemType": 1,
}

# The columns each table declares NOT NULL with no default. The insert fails on one left out, naming
# it.
TABLES = {
    "studio": {
        "table": "Studios",
        "name_column": "Title",
        "clean_column": "CleanTitle",
        "required": {
            "Images": "[]",
            "Tags": "[]",
            "MoviesMonitored": 0,
            "Status": 0,
            "TmdbId": 0,
            "MovieCount": 0,
            "SceneCount": 0,
            "TotalMovieCount": 0,
            "TotalSceneCount": 0,
            "SizeOnDisk": 0,
        },
    },
    "performer": {
        "table": "Performers",
        "name_column": "Name",
        "clean_column": "CleanName",
        "required": {
            "Gender": 0,
            "Status": 0,
            "Tags": "[]",
        },
    },
}


def insert(connection, table, columns) -> int:
    names = ", ".join(f'"{column}"' for column in columns)
    placeholders = ", ".join("?" for _ in columns)
    return connection.execute(
        f'INSERT INTO "{table}" ({names}) VALUES ({placeholders})', tuple(columns.values())
    ).lastrowid


def write_scene(connection, args, foreign_id, title, added, performers=()) -> None:
    metadata = {
        "ForeignId": foreign_id,
        # The per-scene route the extension reads by narrows on this column.
        "StashId": foreign_id,
        "Title": title,
        "CleanTitle": "".join(title.lower().split()),
        "SortTitle": title.lower(),
        **SCENE_METADATA_REQUIRED,
    }
    # The instance lists a scene under a studio through these two columns alone.
    if args.studio_foreign_id:
        metadata["StudioForeignId"] = args.studio_foreign_id
        metadata["StudioTitle"] = args.studio_title or args.studio_foreign_id
    # The scene's credits: two parallel lists the instance projects as performerForeignIds and
    # performerNames.
    if performers:
        metadata["PerformerForeignIds"] = json.dumps([p["foreignId"] for p in performers])
        metadata["PerformerNames"] = json.dumps([p["name"] for p in performers])
    if args.release_date:
        metadata["ReleaseDate"] = args.release_date
        # With this one null the instance fails to build its import notification, and completes the
        # import without sending it.
        metadata["ReleaseDateUtc"] = f"{args.release_date} 00:00:00"
        metadata["Year"] = int(args.release_date[:4])

    insert(
        connection,
        SCENE_TABLE,
        {
            # The foreign id rather than the title, so two scenes under one title have two paths.
            "Path": f"{args.root_folder_path.rstrip('/')}/{foreign_id}",
            "Monitored": args.monitored == "true",
            "QualityProfileId": args.quality_profile_id,
            "MovieMetadataId": insert(connection, SCENE_METADATA_TABLE, metadata),
            "Tags": "[]",
            "Added": added,
        },
    )


def write_entity(connection, args, added) -> None:
    shape = TABLES[args.kind]
    # A performer the instance made from a scene's credits is hidden: 0 hidden, 1 visible.
    visibility = {"Visibility": 0} if args.visibility == "hidden" else {}
    insert(
        connection,
        shape["table"],
        {
            **visibility,
            "ForeignId": args.foreign_id,
            "QualityProfileId": args.quality_profile_id,
            "RootFolderPath": args.root_folder_path,
            # The instance's own add-time search, which could start a download.
            "SearchOnAdd": 0,
            shape["name_column"]: args.title,
            shape["clean_column"]: "".join(args.title.lower().split()),
            "Monitored": args.monitored == "true",
            **shape["required"],
            "Added": added,
        },
    )


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--kind", required=True, choices=sorted([*TABLES, "scene"]))
    parser.add_argument("--foreign-id", help="the id the instance is addressed by")
    parser.add_argument("--title")
    parser.add_argument(
        "--scenes",
        help="json list of {foreignId,title,performers?:[{foreignId,name}]}, in place of the two above",
    )
    parser.add_argument("--quality-profile-id", required=True, type=int)
    parser.add_argument("--root-folder-path", required=True)
    parser.add_argument("--monitored", default="false", choices=["true", "false"])
    parser.add_argument("--studio-foreign-id")
    parser.add_argument("--studio-title")
    parser.add_argument("--release-date", help="yyyy-mm-dd")
    parser.add_argument("--visibility", choices=["hidden", "visible"], help="a performer's")
    args = parser.parse_args()

    connection = sqlite3.connect(DATABASE)
    try:
        added = connection.execute("SELECT datetime('now')").fetchone()[0]
        if args.kind != "scene":
            write_entity(connection, args, added)
        elif args.scenes:
            for scene in json.loads(args.scenes):
                write_scene(
                    connection,
                    args,
                    scene["foreignId"],
                    scene["title"],
                    added,
                    scene.get("performers", ()),
                )
        else:
            write_scene(connection, args, args.foreign_id, args.title, added)
        connection.commit()
    finally:
        connection.close()


if __name__ == "__main__":
    main()
