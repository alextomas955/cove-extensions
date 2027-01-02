---
id: route-by-studio-or-tag
title: Send a studio or tag to its own folder
sidebar_position: 6
description: Route one studio's or one tag's items to a destination of their own, such as another drive.
---

A routing rule sends some items to a different place than **Where files go**. For example, you can put
everything from one studio on a second drive. For those items, the rule replaces your usual folder
template.

## Add a studio rule

1. Open **Settings → Extensions → Renamer**. **Settings** is the gear icon at the top right of Cove.
2. Scroll down to **Destination routing** and find **Per-studio destinations**. Turn on the switch beside it.
3. In **Studio**, start typing a studio's name and select it from the list. The name moves above the box.
4. In **Library path**, select where to move its items. A library path is a folder where Cove
   looks for your files. If the folder is not in the list, first add it under
   **Settings → Library → Paths & Storage**. Then start again at step 1.
5. In **Folder template**, type the folders to make under that path, for example `Northwind/$year`.
   Leave it empty to put the files directly in that library path.
6. Select **Add studio rule**. The rule moves above a new empty row. Until you do this, the rule does not
   count.
7. Select **Save changes** in the bar at the bottom of the window.

   ![Selecting Northwind Films, then /data2 in Library path. After Add studio rule and Save changes, the bar says Settings saved.](../img/routing-studio-rule.webp)

   The picture starts after step 2, with the switch on.

8. Under **Run & automation**, select **Dry run** and check the destination of each file. The studio's
   files show the new folder, such as `/data2/Northwind/2021`.
9. Select **Rename _N_ files** to move the files.

A tag rule works the same way under **Per-tag destinations**.

## Which rule wins

Renamer checks rules in this order, and the first match decides where an item goes:

1. **Excludes**. A matched item is not renamed at all.
2. **Unorganized destination**, if you turned it on. It takes every item without
   [Cove's Organized mark](./choose-what-gets-renamed#rename-only-organized-items).
3. **Per-tag destinations**.
4. **Per-studio destinations**.
5. **Source-path destinations**. They match the folder a file is in now. See
   [Source-path destinations](../settings#source-path-destinations).
6. The kind's **Own folder**, if it has one.
7. The default in **Where files go**.

If two tag rules or two studio rules match one item, see
[When two rules of one kind match](../settings#when-two-rules-of-one-kind-match).

## Good to know

- **A studio rule also covers its sub-studios.** A rule on a parent studio moves files from every
  sub-studio that has no rule of its own. To send one somewhere else, give it its own rule.
- **There are no rules for performers.** You can use `$performers` in a filename or folder template.
