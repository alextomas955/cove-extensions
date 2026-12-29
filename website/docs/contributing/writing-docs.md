---
sidebar_position: 10
---

# Writing docs

The extension pages on this site are written for people who run Cove, not for developers. Aim for a
reader who has never opened the extension's settings and wants one thing done.

## Where the files live

- An extension's user docs live in `extensions/<Name>/docs/`. The site reads that folder directly, so
  there is no second copy to keep in step.
- Screenshots and animations go in `extensions/<Name>/docs/img/`.
- Contributor pages, like this one, live in `website/docs/contributing/`.
- The home page is `website/src/pages/index.tsx`.
- An extension's `README.md` is a short entry point: what it is, how to install it, links to the site, and
  one line for contributors. It ships in the package, so keep build steps out of it.

## Page types

Each page does one job. Renamer's docs show the layout.

| Page            | What it is for                                                                                                                      |
| --------------- | ----------------------------------------------------------------------------------------------------------------------------------- |
| Feature page    | The extension's home page, `index.mdx`, and the link people share. See [Write the feature page](#write-the-feature-page).           |
| Quick start     | Install to first result in numbered steps, with a picture where [Choose a picture](#choose-a-picture) says so.                      |
| How-to guides   | One goal per page: a short intro, numbered steps with [pictures](#choose-a-picture), then **Good to know** (a few bullets at most). |
| Troubleshooting | Every badge, each message whose fix needs more than the message says, and the rare cases.                                           |
| Reference       | Every setting or token, in the order the UI shows them. Neutral and complete.                                                       |
| Changelog       | User impact per release. See [Releasing](./releasing).                                                                              |

A page for contributors, such as how an extension works inside, goes under a **For contributors**
category at the end of the extension's sidebar.

## Write the feature page

The reader has the link from someone else and has never seen the extension. The page shows what it does for
them and what it needs, so that they can decide to install it.

- Put `Hero` first, then one `Feature` for each thing the reader gets, the most wanted first. Both come from
  `website/src/components/FeaturePage`, and the last thing inside each is its picture.
- Say in the headline and in each heading what the reader gets, as a plain fact.
- Use two or three short sentences for a feature, then a link to its guide.
- Start an animation at the feature, not on the way to it. The guides show the way. This replaces the rule
  for guide animations that they show how to get there.
- You can outline values in a picture when the feature is about those values.
- State what the extension needs, and what it cannot undo.
- Keep reference tables on other pages.
- Set `image` in the front matter to `./img/social.jpg`, a picture of 1200 x 630 pixels. Chat programs show
  it when someone shares the link.

`Hero` takes the name from the extension's manifest, and shows **Not released yet** until the registry
file lists a version.

## What goes on a page

- Change only the pages whose claims or instructions changed. A refactor or a test change needs no user
  docs.
- Before you add a paragraph to a how-to, ask whether most readers need it. If not, put it on the
  troubleshooting or reference page and link to it.
- Explain a thing in full once, and link to it from everywhere else.
- Give a setting one table row: the label as shown, one sentence, the default and the valid values.
- Leave out text about the page itself: what it covers, what it skips, or a summary at the end.

## Write steps people can follow

- Start the page with what the reader gets, in one or two sentences.
- Speak to the reader as "you", in the active voice and the present tense.
- Write headings in sentence case. Start a task heading with the plain verb: "Add a studio rule", not
  "Adding a studio rule".
- One action per numbered step. Say where before what: "Under **Run & automation**, select **Dry
  run**."
- Write UI labels in bold, spelled exactly as the UI shows them. Bold is for a control, field, badge or
  message heading.
- Use italics for a sentence the page shows, and for a value such as _Not renamed_.
- Write a menu path as one bold run with arrows: **Settings → Extensions → Discover**.
- Include the last click, such as **Save changes**.
- Say "select", not "click", so the step reads the same with a keyboard or a touch screen.
- Use full forms: "cannot", "does not". Keep a contraction only inside a quoted UI message.
- Keep implementation details out of user pages. The reader needs what happens, not how the job
  scheduler or the database does it.
- Show a template or command next to what it produces. For anything that moves files, show the folders
  before and after.
- Check every claim against the code or the running app before you write it. If the code ignores a
  setting, describe what the code does and report the defect.

## Write warnings and messages

- Put a `:::warning[Title]` before the steps when they have an effect the reader cannot undo. Use at most
  one per page. Nothing else is a warning.
- Use at most one admonition of any kind per section, and never two in a row.
- Give every message table the columns **Message** and **What to do**. Add **What it means** only when the
  message does not explain itself. Set the message in bold.
- Leave a message out of troubleshooting when it already tells the reader what to do.

## Use one word for one thing

| Use                                                                         | Do not use                                                 |
| --------------------------------------------------------------------------- | ---------------------------------------------------------- |
| have                                                                        | own, except in a quoted UI message                         |
| hard link, link                                                             | second name                                                |
| video (in Cove), scene (in Whisparr or StashDB)                             | "the scene's page in Cove"                                 |
| the Whisparr Sync page, the Renamer page                                    | the settings tab, this tab                                 |
| tab, only for a tab on a video, studio or performer page                    | tab for an extension's own page                            |
| studio, performer or video                                                  | entity                                                     |
| sub-studio                                                                  | child studio                                               |
| badge                                                                       | pill                                                       |
| Move the pointer over a card and select the checkbox in its top left corner | tick a card, select a card                                 |
| sidecar file                                                                | companion file                                             |
| drive                                                                       | volume, except in a setting's label                        |
| job, and "library sync" for that one action                                 | run, as a noun in the Whisparr Sync docs                   |
| older scenes                                                                | back catalog                                               |
| Whisparr's exclusion list                                                   | Import List Exclusions, except in a menu path or a quote   |
| unavailable (a control), off (a switch)                                     | disabled, turned off, greyed out, except in a quoted label |
| at the bottom of the page                                                   | at the foot of the page                                    |
| Cove 1.9.0 or later                                                         | or newer                                                   |
| **Save changes**                                                            | **Save**, for the save bar                                 |
| URLs, for Cove's field                                                      | web addresses                                              |

## Choose a picture

A picture shows where a control is, not only the control. Someone who has never opened the page must
recognize the window around it.

| The step                                                                        | Use                                                                    |
| ------------------------------------------------------------------------------- | ---------------------------------------------------------------------- |
| The reader must find a place, such as a tab, an icon or a page in the settings. | An animation from a page they know, such as **Videos**, to that place. |
| The point is a change, such as a preview that updates as you type.              | An animation.                                                          |
| The reader is already on the page and must recognize or read something.         | A still.                                                               |
| The text says enough, such as **Save changes** at the bottom of the page.       | No picture.                                                            |

Show each way once per page. If a control is an icon, also name the icon in the step and let its
tooltip show in the animation.

## Take screenshots

Take screenshots from a clean Cove with invented data, never from your own library. Real file paths,
account names and titles end up on a public site.

1. Start a disposable Cove with the extension installed. `startHarness()` in
   `tests/e2e/lib/harness.mjs` does this in Docker, and `tests/e2e/lib/seed-media.mjs` adds media. Give
   the items made-up titles, studios and dates.
2. Drive it with Playwright at a viewport about 1040 px wide, with `deviceScaleFactor: 2` and
   `colorScheme: "dark"`. Cove draws its phone layout below 1024 px. If a page looks cramped, use a
   wider window.
3. Wait until what you are showing has finished loading, such as every row of a table.
4. Crop to about 800 px of the window, the width of the text column on this site, so text in the
   picture stays as large as text on the page. When the way there is already shown, crop to the card
   with about 16 px of padding, or to a dialog's own border.
5. Save as JPEG at quality 88. A card is usually 30 to 150 KB.
6. Open every image, and every frame of an animation, and check nothing is cut off. Extract frames
   with `magick demo.webp -coalesce frame-%02d.png`.

Capture every image at 2x. The site draws a picture at half its pixels, so a small card keeps the size
it has in Cove.

## Make an animation

Start on a page the reader knows, with Cove's top menu in the frame. Show the pointer going to each
control and a ring at each click. You may draw the pointer and the ring, but nothing else.

Capture one frame per state and join them into an animated WebP with ImageMagick:

```sh
magick -loop 0 -delay 150 f000.png f001.png -delay 300 f002.png \
  -strip -quality 90 -define webp:method=6 demo.webp
```

`-delay` is in hundredths of a second and applies to the frames after it. Aim for 4 to 12 seconds and
under 600 KB, and hold the last frame for about 2 seconds.

Save animations as `.webp` and stills as `.jpg`. The site puts a **Stop animation** button under every
`.webp`, and shows only the first frame to a reader whose system asks for reduced motion.

## Strip metadata before you commit

GitHub does not remove metadata from files in a repository. Strip it yourself as the last step,
after any cropping or resizing, because re-saving an image can add headers back. Then check:

```sh
exiftool -all= -overwrite_original extensions/<Name>/docs/img/*
exiftool -a -G1 -s extensions/<Name>/docs/img/* | grep -v -E '^\[(System|ExifTool|File|Composite)\]'
```

The second command should print only image structure, such as width, height and animation timing.
Then look at every image yourself for names, paths or anything else that is yours.

## Add an image to a page

```md
![The Where files go section with a folder template of $studio/$year.](./img/where-files-go.jpg)
```

- Write alt text that says what the image shows, in one sentence under about 150 characters.
  Someone reading only the alt text should still follow the page.
- Put the image right after the step it illustrates.
- The site adds the frame, the shadow and a link that opens the picture at full size. Do not add
  borders or text inside the image.

## Markdown and MDX

- A `.md` page is plain CommonMark. Rename it to `.mdx` to use an admonition or a component.
- Write an admonition title in brackets: `:::tip[Run a dry run first]`.
- In `.mdx`, keep `{`, `}` and `<` inside backticks, and do not use `&` in alt text.
- Link to another page with a relative path and no extension, such as `../settings#where-files-go`.
- Refer to a repo file in backticks or with a full `github.com` URL.
- When you rename or remove a page, add an entry to the `plugin-client-redirects` list in
  `website/docusaurus.config.ts`.

## Preview the site

```sh
cd website
npm ci
npm start          # live preview while you edit
npm run build      # the check CI runs; fails on any broken link
```
