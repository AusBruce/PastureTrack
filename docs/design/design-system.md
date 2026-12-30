# PastureTrack – Design System (UI Design V1, Forest Green)

Related: [Frontend architecture](../architecture/frontend-architecture.md) · [Requirements](../product/product-requirements.md)

Introduced in PT-007. No reference image is stored in the repository; this page records the specification that was built. Tokens are defined in [`_tokens.scss`](../../frontend/src/styles/_tokens.scss).

## Principles

A calm operational tool for daily use: dark green navigation, off-white workspace, white surfaces, subtle borders and restrained shadows. No decorative charts, gradients or figures without a data source.

## Colour

| Token | Value | Use |
| --- | --- | --- |
| `--pt-primary` | `#123d32` | Sidebar, mobile header, primary buttons |
| `--pt-primary-hover` | `#1b5042` | Reserved for hover on primary surfaces |
| `--pt-secondary` | `#217a52` | Focus outline on light surfaces |
| `--pt-accent` | `#d4f78b` | Active navigation, brand, focus outline on green |
| `--pt-background` | `#f5f7f4` | Workspace |
| `--pt-surface` | `#ffffff` | Cards and toolbar |
| `--pt-text-primary` | `#172b24` | Text |
| `--pt-text-secondary` | `#55657a` | Supporting text |
| `--pt-border` | `#dce5df` | Decorative borders |
| `--pt-success`, `--pt-warning`, `--pt-danger`, `--pt-offline` | `#16834b`, `#e99a16`, `#dc4545`, `#64748b` | Status; not yet used directly |
| `--pt-success-strong`, `--pt-warning-strong` | `#16834b`, `#9a6200` | Status accents and icons on white (dashboard collar cards) |

### Contrast

`--pt-text-secondary` is darker than the `#64748b` baseline, which is only 4.42:1 on the background.

| Pair | Ratio |
| --- | --- |
| Text on background | 13.85 |
| Secondary text on background / surface | 5.52 / 5.95 |
| White on primary | 12.07 |
| Active navigation (primary on accent) | 10.05 |
| Focus outline: secondary on background / accent on primary | 4.91 / 10.05 |

**Status colours:** on white, warning is 2.31:1 and danger 4.22:1. Neither may carry text, and warning alone may not mark a control or icon. Use the `-strong` variants where status must be seen on white, and always pair colour with a label or icon. Danger has no darker variant yet.

## Typography

Inter (variable, bundled through `@fontsource-variable/inter`, OFL-1.1) with a system fallback.

| Role | Size and weight |
| --- | --- |
| Page title | 32px / 700 (26px below 768px) |
| Section title | 20px / 600 |
| Navigation | 15px / 500 |
| Body | 14px / 400 |
| Supporting | 12px / 400 |
| Summary card label / value | 14px / 500, 28px / 700 |

## Spacing and shape

A 4px scale (`--pt-space-1` to `--pt-space-8`). Card gap 20px, card radius 12px, control radius 10px. Sidebar 248px, toolbar 72px (64px on mobile), navigation items 48px. Content padding 24px, 20px below 1024px and 16px below 768px.

## Layout

| Width | Navigation | Dashboard summary |
| --- | --- | --- |
| 1280px and above | Fixed sidebar | Four columns; map beside alerts |
| 1024–1279px | Fixed sidebar | Two columns, stacked detail |
| 768–1023px | Overlay drawer behind a menu button | Two columns |
| Below 768px | Overlay drawer, green header with brand | Two columns; alerts above paddocks |

Summary cards are at least 112px high below 600px and 132px from 600px, and grow with their content. A very narrow or enlarged-text viewport (below 22em) uses one column. A metric without data shows an em dash, read as "No data available". The two lower panels are reordered in the DOM, not with CSS `order`, so reading order matches what is seen.

## Components and icons

- Angular Material for the sidenav, toolbar, buttons and icons (the navigation links are plain anchors: the list module would add Angular forms to the initial bundle), themed through `mat.theme` and the public `*-overrides` mixins. Do not style Material's internal classes.
- Tooltips use the native `title` attribute. `MatTooltip` would add about 70 kB to the initial bundle for two buttons that already have accessible names.
- Icons and the brand mark are original inline SVG ([`icons.ts`](../../frontend/src/app/core/icons.ts), [`brand.ts`](../../frontend/src/app/layout/brand.ts)). Nothing loads from a CDN.
- `app-page-header` gives each page its single `h1`; `app-empty-state` is a titled surface without data; `app-metric-card` (Dashboard only) holds a headline figure.

## Accessibility

Skip link; banner, navigation, main and (wide layout) complementary landmarks; `aria-current` on the active link; drawer as a modal dialog with focus trapping and Escape. Material removes some focus outlines, so check keyboard focus on every new component.

Focus rules:

- Dismissing the drawer (Escape, close button or backdrop) returns focus to the menu button.
- Choosing another destination moves focus to the content.
- A layout change that hides or removes the focused control moves focus to the menu button or the content.

Under reduced motion, transition durations are `0s`, except a 1ms `transform` transition on the drawer, which Material waits for if the preference changes while the page is open. Do not use a near-zero duration on every element: it delays inherited `visibility` and fires extra `transitionend` events, which broke the drawer's focus return.

These measures support NFR-006; a screen reader check has not yet been done.
