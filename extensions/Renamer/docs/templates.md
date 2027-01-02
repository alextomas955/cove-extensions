---
id: templates
title: Naming templates
sidebar_position: 5
description: Every token, preset and rule for a filename or folder template.
---

A naming template is the pattern for each new filename or folder. It is plain text with tokens. A token,
such as `$title`, is a placeholder: Renamer puts the item's own title there.

Type a template under **Settings → Extensions → Renamer**, in **Filename template** or **Folder
template**. You can also select a token in the list below **Filename template**. It is added to the template
field that had the cursor last. The **Live preview** shows the result on sample files as you type.

![Selecting presets and typing a template, with the live preview updating to match.](./img/live-preview-demo.webp)

## A worked example

The default filename template is:

```text
{$date - }$title{ [$resolution]}
```

For a 1080p video titled _The Matrix_ dated 1999-03-31, it produces:

```text
1999-03-31 - The Matrix [1080p].mp4
```

When a value is missing, its group is left out:

| The item has               | Filename                              |
| -------------------------- | ------------------------------------- |
| Title, date and resolution | `1999-03-31 - The Matrix [1080p].mp4` |
| Title and resolution       | `The Matrix [1080p].mp4`              |
| Title only                 | `The Matrix.mp4`                      |

Renamer always adds the file extension at the end.

## Syntax

- **Tokens** start with `$`, such as `$title`. For a literal dollar sign, type `$$`.
- **Groups** are inside `{ }`. When every token in a group is empty, the whole group is left out. Put
  the dash inside the group. For an item without a date, `{$date - }$title` gives `The Matrix`, but
  `$date - $title` gives a name that starts with a dash. A group inside another group is also
  left out when the outer group's own tokens are empty.
- **Folders** are separated by `/`, such as `$studio/$year`. Do not use `\`, and do not type a full
  path, because each part of it becomes a new folder. A folder whose tokens are all empty is left out.

## Presets

A button under **Presets** puts one of these templates in **Filename template**. The folder template
does not change.

| Preset                                | Template                             |
| ------------------------------------- | ------------------------------------ |
| Date - Title [Resolution] _(default)_ | `{$date - }$title{ [$resolution]}`   |
| Title [Resolution]                    | `$title{ [$resolution]}`             |
| Studio - Title [Resolution]           | `{$studio - }$title{ [$resolution]}` |
| Date - Title                          | `{$date - }$title`                   |
| Performers - Title                    | `{$performers - }$title`             |

## Token reference

A token with no value is left out. An image has no codec, for example.

Each sample in the **Live preview** has a value for every token that its kind can have. With the default
settings, a token that is missing from the image sample is one that images never have.

| Token           | What it gives                                                                               | Example                         |
| --------------- | ------------------------------------------------------------------------------------------- | ------------------------------- |
| `$title`        | The item's title. If it has none, see [What gets renamed](./settings#what-gets-renamed).    | `The Matrix`                    |
| `$date`         | The item's date, in the **Date format** you set.                                            | `1999-03-31`                    |
| `$studio`       | The studio name.                                                                            | `Studio Ghibli`                 |
| `$performers`   | The performer names, joined as the **Performers** card says.                                | `Carrie-Anne Moss Keanu Reeves` |
| `$resolution`   | The resolution label. See [below](#resolution-labels).                                      | `1080p`                         |
| `$year`         | The year of the item's date.                                                                | `1999`                          |
| `$tags`         | The tag names, joined as the **Tags** card says.                                            | `Action Sci-Fi`                 |
| `$studioCode`   | The item's **Studio Code** in Cove.                                                         | `SG-042`                        |
| `$parentStudio` | The nearest parent studio's name.                                                           | `Toho`                          |
| `$director`     | The director (videos only).                                                                 | `Lana Wachowski`                |
| `$duration`     | The file's length, in the **Duration format** you set.                                      | `02-16-00`                      |
| `$videoCodec`   | The video format.                                                                           | `h264`                          |
| `$audioCodec`   | The audio format.                                                                           | `aac`                           |
| `$frameRate`    | The frame rate, to two decimals.                                                            | `23.98`                         |
| `$bitrate`      | The amount of data per second, in kbps.                                                     | `4500`                          |
| `$height`       | The exact height. See [below](#height-labels).                                              | `1080p`                         |
| `$width`        | The width in pixels.                                                                        | `1920`                          |
| `$ext`          | The file extension. Renamer adds it for you, so `$ext` does nothing in a filename template. | `mp4`                           |

When Cove knows only the year or the month of a date, `$date` does not add the missing part. It gives
`1999` or `1999-03`, unless your **Date format** shows only what is known.

### Resolution labels

`$resolution` is the label Cove shows on the item.

| Size               | `$resolution` |
| ------------------ | ------------- |
| 256 x 144          | `144p`        |
| 426 x 240          | `240p`        |
| 640 x 360          | `360p`        |
| 854 x 480          | `480p`        |
| 960 x 540          | `540p`        |
| 1280 x 720         | `720p`        |
| 1920 x 1080        | `1080p`       |
| 2560 x 1440        | `1440p`       |
| 3840 x 2160        | `4K`          |
| 5120 x 2880        | `5K`          |
| 6144 x 3384        | `6K`          |
| 7168 x 4032        | `7K`          |
| 7680 x 4320        | `8K`          |
| 9840 x 4100 and up | `HUGE`        |

Any other size takes the label of the nearest row, measured on the longer edge. When the shorter edge
is within 5% of a higher row, that row's label is used, so 1440 x 1080 is `1080p`. A portrait video gets the
label of the same landscape shape. A very wide video is labelled by its long edge, so 2560 x 1080 is
`1440p`. A file with no stored size gets no label, and neither does a frame smaller than about 140 pixels on both edges.

### Height labels

`$height` is the exact height, such as `432p`. From 2160 up it is a K label, such as `4K`.

## Tokens with several values

`$performers` and `$tags` are lists. The **Performers** and **Tags** cards under **Token settings** set
the separator, the order, the maximum count, and which names to include. A card appears when your
template uses its token. See [Token settings](./settings#token-settings).
