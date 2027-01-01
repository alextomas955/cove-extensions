# Design System: Cove extensions

This file has no token values on purpose. Cove injects its colors when it starts, and another theme changes them. A copy
here would be wrong on every theme but one.

## Overview

The look is decided. An extension has the look of Cove, the app that it runs in, and has no visual identity of its own.
Do not propose another palette, typeface or visual direction.

Every extension screen is one where a person completes a task. It is never a showcase.

The docs site in `website/` is separate. It has its own look, in `website/src/css/custom.css`.

## Colors

- Use Cove's role classes, such as `bg-card`, `text-foreground` and `border-border`.
- Show a state with the shared `StatusPill`, `StatusText` or `HueText`. A state is never only a color.
- Write no hex value, except in the logo of another product.

## Typography

Cove's type scale and font. The small uppercase label above a field is Cove's own label style. Keep it.

## Layout

Follow "Phone layouts" in `website/docs/contributing/authoring-patterns.md`. Each view works at 320 px.

## Components

Take a form field from `shared/ui-shared`. Take any other component from `@cove/runtime/components` first, then from
`shared/ui-shared`. Write your own markup last.

A card inside a section card is Cove's own settings layout. Keep it.

## Do's and Don'ts

- **Do** run `npm run check:host-classes` after a change. A class that Cove has no style for does nothing and gives no error.
- **Don't** add a stylesheet. The CSS of an extension changes every page of Cove.
- **Don't** add a font, an overlay library or a native `<dialog>`.
