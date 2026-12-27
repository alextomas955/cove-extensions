---
id: route-by-studio-or-tag
title: Send a studio or tag to its own folder
sidebar_position: 2
description: Route one studio's or one tag's items to a destination of their own, such as another drive.
---

A routing rule sends some items to a different place than **Where files go**. For example, you can put
everything from one studio on a second drive.

![A per-studio rule sending Northwind Films to /data2 with the folder template Northwind/$year.](../img/routing-studio-rule.jpg)

## Add a studio rule

1. On the Renamer page, go to **Destination routing**.
2. Turn on the switch beside **Per-studio destinations**.
3. In **Studio**, start typing a studio's name and select it from the list.
4. In **Under**, select the library path to move its items to.
5. In **Folder template**, type the folders to make under that path, for example `Northwind/$year`.
   Leave it blank to put the files directly in that library path.
6. Select **Add studio rule**.
7. Under **Run & automation**, select **Dry run** and check the **Destination** column.
8. Select **Close**, then **Save changes**. The files move at the next rename.

A tag rule works the same way under **Per-tag destinations**.

## Which rule wins

Renamer checks rules in this order, and the first match decides where an item goes:

1. **Excludes**. A matched item is not renamed at all.
2. **Unorganized destination**, if you turned it on.
3. **Per-tag destinations**.
4. **Per-studio destinations**.
5. **Source-path destinations**.
6. The kind's **Own folder**, if it has one.
7. The default in **Where files go**.

If two tag rules or two studio rules match one item, see
[When two rules of one kind match](../settings#when-two-rules-of-one-kind-match).

## Good to know

- **A studio rule also covers its sub-studios.** A rule on a parent studio moves files from every
  sub-studio that has no rule of its own. To send one somewhere else, give it its own rule.
- **A rule replaces the default folder template.** Renamer does not add the two together.
- **There are no rules for performers.** You can use `$performers` in a filename or folder template.
- **The unorganized route comes first.** When **Unorganized destination** is on, an unorganized item
  goes there even if a studio or tag rule matches it.
- **A rule can also match the folder a file is in.** See
  [Source-path destinations](../settings#source-path-destinations).
