#!/usr/bin/env python3
"""Writes catalogue rows and import history straight into a Whisparr instance's own database.

The routes that add an entity resolve it against the vendor's metadata service, and no route creates
history. Runs inside the container as the app's own user, with the app up.

Takes one JSON document: `studios`, `performers`, `scenes`, `movies` and `history`, each optional, with
the `qualityProfileId` and `rootFolderPath` that the first four need. Prints the history rows it wrote.
"""

import json
import re
import sqlite3
import sys
from datetime import datetime, timedelta, timezone

DATABASE = "/config/whisparr5.db"

# Below, the columns each table declares NOT NULL with no default. A column added by a later build
# keeps the default that build chose.
STUDIO_REQUIRED = {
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
}

PERFORMER_REQUIRED = {"Gender": 0, "Status": 0, "Tags": "[]"}

SCENE_METADATA_REQUIRED = {
    "MetadataSource": 0,
    "Images": "[]",
    "OriginalLanguage": 1,
    # Released. Whisparr searches by itself for nothing else.
    "Status": 3,
    # In minutes. Zero makes sample detection fall back to a floor of seconds. A real runtime that the
    # fixture file is shorter than makes it hold the import as a sample.
    "Runtime": 0,
    "Recommendations": "[]",
    # The row's kind: 0 renders as a movie and 1 as a scene.
    "ItemType": 1,
}

# The integers written into History.EventType. The order of the app's published enum does not give
# their names, so those are read back through its API.
EVENT_TYPES = [1, 3]

# The stored shape, where `quality` is a quality definition's id. The API answers with an object there,
# and an object in this column fails the whole request.
QUALITY = json.dumps({"quality": 7, "revision": {"version": 1, "real": 0, "isRepack": False}})

# The scene every history row belongs to. The app's reader drops a history row that has none.
HISTORY_SCENE = {
    "foreignId": "cove-e2e-seeded-scene",
    "title": "Cove E2E Seeded Scene",
    "monitored": True,
}


def insert(connection, table, values) -> int:
    reject_column_mismatch(connection, table, values)
    columns = ", ".join(f'"{column}"' for column in values)
    placeholders = ", ".join("?" for _ in values)
    return connection.execute(
        f'INSERT INTO "{table}" ({columns}) VALUES ({placeholders})', tuple(values.values())
    ).lastrowid


def reject_column_mismatch(connection, table, values) -> None:
    """Names every column on which this file and the pinned build's schema disagree."""
    schema = list(connection.execute(f'PRAGMA table_info("{table}")'))
    unknown = sorted(set(values) - {name for _, name, *_ in schema})
    missing = sorted(
        name
        for _, name, _, not_null, default, key in schema
        if not_null and default is None and not key and name not in values
    )
    if unknown or missing:
        raise SystemExit(
            f"whisparr-seed: {table} has no column [{', '.join(unknown)}] "
            f"and requires a value for [{', '.join(missing)}]."
        )


def clean(title) -> str:
    # As the instance cleans a name, or it does not find the studio of a scene that it searches for.
    return re.sub(r"[\W_]+", "", title.lower())


def timestamp(minutes_ago=0) -> str:
    return f"{datetime.now(timezone.utc) - timedelta(minutes=minutes_ago):%Y-%m-%d %H:%M:%S}"


def entity_columns(entity, quality_profile_id, root_folder_path) -> dict:
    """The columns Studios and Performers share."""
    return {
        "ForeignId": entity["foreignId"],
        "QualityProfileId": quality_profile_id,
        "RootFolderPath": root_folder_path,
        # The instance's own add-time search, which could start a download.
        "SearchOnAdd": 0,
        "Monitored": entity.get("monitored", False),
        "Added": timestamp(),
    }


def write_studio(connection, studio, **placed) -> None:
    # An add of a scene released before this day is refused.
    after_date = {"AfterDate": f"{day} 00:00:00"} if (day := studio.get("afterDate")) else {}
    insert(
        connection,
        "Studios",
        {
            **STUDIO_REQUIRED,
            **entity_columns(studio, **placed),
            **after_date,
            "Title": studio["title"],
            "CleanTitle": clean(studio["title"]),
        },
    )


def write_performer(connection, performer, **placed) -> None:
    # A performer the instance made from a scene's credits is hidden: 0 hidden, 1 visible.
    visibility = {"Visibility": 0} if performer.get("visibility") == "hidden" else {}
    insert(
        connection,
        "Performers",
        {
            **PERFORMER_REQUIRED,
            **entity_columns(performer, **placed),
            **visibility,
            "Name": performer["title"],
            "CleanName": clean(performer["title"]),
        },
    )


def write_movie(connection, movie, **placed) -> None:
    """A movie is a row of the scenes' tables with a kind of its own. TMDb's number is its foreign id."""
    write_scene(
        connection,
        movie,
        **placed,
        kind={
            "ItemType": 0,
            "StashId": None,
            "TmdbId": int(movie["foreignId"]),
            "Overview": movie["overview"],
            "Website": movie["website"],
        },
    )


def write_scene(connection, scene, quality_profile_id, root_folder_path, kind=None) -> int:
    """A scene is two rows: its catalogue entry, and the entry the instance monitors."""
    foreign_id = scene["foreignId"]
    metadata = {
        **SCENE_METADATA_REQUIRED,
        "ForeignId": foreign_id,
        # Answered as the scene's `stashId`. A read by `stashId` matches it before ForeignId.
        "StashId": foreign_id,
        "Title": scene["title"],
        "CleanTitle": clean(scene["title"]),
        "SortTitle": scene["title"].lower(),
        **(kind or {}),
    }
    # The instance lists a scene under a studio through these two columns alone.
    if studio_id := scene.get("studioForeignId"):
        metadata["StudioForeignId"] = studio_id
        metadata["StudioTitle"] = scene["studioTitle"]
    # The scene's credits: two parallel lists the instance projects as performerForeignIds and
    # performerNames.
    if performers := scene.get("performers"):
        metadata["PerformerForeignIds"] = json.dumps([p["foreignId"] for p in performers])
        metadata["PerformerNames"] = json.dumps([p["name"] for p in performers])
    if release_date := scene.get("releaseDate"):
        metadata["ReleaseDate"] = release_date
        # The instance's release search fails when this one is null.
        metadata["ReleaseDateUtc"] = f"{release_date} 00:00:00"
        metadata["Year"] = int(release_date[:4])

    metadata_id = insert(connection, "MovieMetadata", metadata)
    # The instance lists a scene under a performer through these rows alone.
    for order, performer in enumerate(scene.get("performers", [])):
        insert(
            connection,
            "Credits",
            {
                "MovieMetadataId": metadata_id,
                "PerformerForeignId": performer["foreignId"],
                "PersonName": performer["name"],
                "Type": 0,
                "Order": order,
            },
        )
    return insert(
        connection,
        "Movies",
        {
            # The foreign id rather than the title, so two scenes under one title have two paths.
            "Path": f"{root_folder_path.rstrip('/')}/{foreign_id}",
            "Monitored": scene.get("monitored", False),
            "QualityProfileId": quality_profile_id,
            "MovieMetadataId": metadata_id,
            "Tags": "[]",
            "Added": timestamp(),
        },
    )


def history_scene_id(connection) -> int:
    """The scene is written once: a second seed attaches to the row the first one made."""
    found = connection.execute(
        'SELECT m."Id" FROM "Movies" m JOIN "MovieMetadata" d ON d."Id" = m."MovieMetadataId" '
        'WHERE d."ForeignId" = ?',
        (HISTORY_SCENE["foreignId"],),
    ).fetchone()
    if found:
        return found[0]
    return write_scene(connection, HISTORY_SCENE, quality_profile_id=1, root_folder_path="/media")


def write_history(connection, history) -> list:
    movie_id = history_scene_id(connection)
    event_types = history.get("eventTypes") or EVENT_TYPES
    data = history.get("data") or []
    # Counted so that a second seed's rows have titles of their own.
    already = connection.execute('SELECT COUNT(*) FROM "History"').fetchone()[0]
    rows = []
    for index in range(history["count"]):
        row = {
            "sourceTitle": f"Cove.E2E.Seeded.{already + index}.1080p.WEB-DL",
            "eventType": event_types[index % len(event_types)],
        }
        insert(
            connection,
            "History",
            {
                "MovieId": movie_id,
                "SourceTitle": row["sourceTitle"],
                # Descending, so a reader paging newest-first has one order to see.
                "Date": timestamp(history.get("minutesAgo", 0) + index),
                "Quality": QUALITY,
                "Data": json.dumps((data[index] if index < len(data) else None) or {}),
                "EventType": row["eventType"],
                "DownloadId": f"COVEE2ESEEDED{already + index}",
                "Languages": "[1]",
            },
        )
        rows.append(row)
    return rows


def main() -> None:
    document = json.loads(sys.argv[1])
    placed = {
        "quality_profile_id": document.get("qualityProfileId"),
        "root_folder_path": document.get("rootFolderPath"),
    }
    # The running app also writes this database, so a write can wait for its lock.
    connection = sqlite3.connect(DATABASE, timeout=30)
    with connection:
        for studio in document.get("studios", []):
            write_studio(connection, studio, **placed)
        for performer in document.get("performers", []):
            write_performer(connection, performer, **placed)
        for scene in document.get("scenes", []):
            write_scene(connection, scene, **placed)
        for movie in document.get("movies", []):
            write_movie(connection, movie, **placed)
        history = document.get("history")
        rows = write_history(connection, history) if history else []
    connection.close()
    print(json.dumps(rows))


if __name__ == "__main__":
    main()
