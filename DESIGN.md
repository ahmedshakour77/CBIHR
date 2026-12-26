---
name: API.HR.Node
description: "Enterprise Arabic RTL design system for an HR back-office and executive telemetry platform."
colors:
  primary: "#3b1e54"
  primary-hover: "#2a143e"
  primary-active: "#1c0c2b"
  mid: "#7c609d"
  soft: "#d4bee4"
  ground: "#eeeeee"
  surface: "#ffffff"
  surface-tint: "#f6f2fa"
  accent-soft: "#ede6f3"
  line: "#e3d8ec"
  text: "#2a143e"
  text-secondary: "#3b1e54"
  text-muted: "#654a88"
  on-accent: "#ffffff"
  ok: "#1d6b53"
  warn: "#8a5a11"
  danger: "#a8203c"
typography:
  display:
    fontFamily: "\"IBM Plex Sans Arabic\", Cairo, system-ui, sans-serif"
    fontSize: "2rem"
    fontWeight: 700
    lineHeight: 1.3
  headline:
    fontFamily: "\"IBM Plex Sans Arabic\", Cairo, system-ui, sans-serif"
    fontSize: "1.5rem"
    fontWeight: 700
    lineHeight: 1.35
  title:
    fontFamily: "\"IBM Plex Sans Arabic\", Cairo, system-ui, sans-serif"
    fontSize: "1.25rem"
    fontWeight: 600
    lineHeight: 1.4
  body:
    fontFamily: "\"IBM Plex Sans Arabic\", Cairo, system-ui, sans-serif"
    fontSize: "0.9375rem"
    fontWeight: 400
    lineHeight: 1.7
  label:
    fontFamily: "\"IBM Plex Sans Arabic\", Cairo, system-ui, sans-serif"
    fontSize: "0.8125rem"
    fontWeight: 500
    lineHeight: 1.5
  numeric:
    fontFamily: "Inter, \"IBM Plex Sans Arabic\", system-ui, sans-serif"
    fontSize: "0.9375rem"
    fontWeight: 500
    lineHeight: 1.5
rounded:
  xs: "6px"
  sm: "8px"
  md: "12px"
  lg: "14px"
  xl: "18px"
  full: "999px"
components:
  button-primary:
    backgroundColor: "{colors.primary}"
    textColor: "{colors.on-accent}"
    rounded: "{rounded.sm}"
    height: "2.75rem"
  button-primary-hover:
    backgroundColor: "{colors.primary-hover}"
  button-secondary:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    rounded: "{rounded.sm}"
    height: "2.75rem"
  card:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    rounded: "{rounded.lg}"
  input:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    rounded: "{rounded.sm}"
    height: "2.75rem"
  chip:
    backgroundColor: "{colors.accent-soft}"
    textColor: "{colors.text}"
    rounded: "{rounded.full}"
---

# Design System — API.HR.Node

<!-- impeccable:design-tokens 1 -->

## Overview

An enterprise Arabic RTL design system for a Blazor Server back office. Token-driven, theme-aware, brand-switchable, with no external CSS framework at runtime.

| File | Role | Edit it? |
| :--- | :--- | :--- |
| `design/tokens.json` | **The only hand-written source of token values.** Colour, type, spacing, radius, shadow, control, layout, z-index, motion. | Yes — source of truth |
| `design/build-tokens.cjs` | Generates CSS from JSON (`node design/build-tokens.cjs`, or `--check` in CI). | Only to change generation |
| `design/check-tokens.cjs` | Resolves token graph for every brand × theme and asserts contrast pairs. | Only to add a check |
| `design/check-classes.cjs` | Finds `hr-*` class names used in markup with no stylesheet definition. | Only to add a check |
| `design/check-vars.cjs` | Finds `var(--x)` reads with no fallback whose property is never declared. | Only to add a check |
| `API.HR.Node/wwwroot/css/hr-tokens.css` | Generated tokens, both themes, and brand ramps. | **No — regenerated from JSON** |
| `API.HR.Node/wwwroot/css/hr-components.css` | Personalization layer (`[data-brand]`, `[data-font]`, `[data-font-size]`, `[data-density]`) and BEM `hr-*__*` components. | Yes |
| `API.HR.Node/wwwroot/hr-ui.css` | Core application component layer (`hr-*` classes). | Yes |
| `API.HR.Node/wwwroot/app.css` | Blazor framework defaults, form-validation styling, nav-mode layout. | Yes |
| `API.HR.Node/wwwroot/js/hr-prefs.js` | Applies preferences to `<html>` before first paint; persists to `localStorage('hr-prefs')` and mirrored cookies. | Yes |

**Load-bearing link order in `API.HR.Node/Components/App.razor`:**
`hr-tokens.css → app.css → hr-components.css → hr-ui.css → API.HR.Node.styles.css`
(`hr-ui.css` loads after `hr-components.css` so shared base `.hr-card` / `.hr-btn-sm` / `.hr-input` rules resolve consistently.)

## Colors

| Anchor | Token | Light | Role |
| :--- | :--- | :--- | :--- |
| **Ink** | `--b-800` | `#3B1E54` | Primary accent, headings, solid fills |
| **Mid** | `--b-400` | `#7C609D` | Control edges, interactive borders, icons (`4.51:1` on `#EEEEEE`, `5.23:1` on white) |
| **Soft** | `--b-200` | `#D4BEE4` | Rails, chips, hover tints, focus halo |
| **Ground** | `--ground` | `#EEEEEE` | App canvas and inset wells; neutral in every brand |

Rules reference semantic tokens (`--surface`, `--surface-2`, `--surface-raised`, `--ground`, `--line`, `--line-soft`, `--line-strong`, `--line-control`, `--text`, `--text-2`, `--text-muted`, `--accent`, `--accent-hover`, `--accent-soft`, `--ok`, `--warn`, `--danger`), never raw ramp steps. Dark mode flips only the semantic layer via `[data-theme="dark"]` and `prefers-color-scheme: dark`.

## Typography

- **UI Family (`--font-ui`)**: `"IBM Plex Sans Arabic", Cairo, system-ui, sans-serif` (user-switchable via `[data-font]` to Cairo, Tajawal, Noto Sans Arabic, Alexandria).
- **Numeric Family (`--font-numeric`)**: `Inter, "IBM Plex Sans Arabic", system-ui, sans-serif` with `font-variant-numeric: tabular-nums` (`.hr-num`, `.num`, `.num-lg`) for aligned figures, counts, percentages, and IDs.
- **Scale**: Display `2rem/700`, H1 `1.5rem/700`, H2 `1.25rem/600`, H3 `1.0625rem/600`, Body `0.9375rem/400`, Label `0.8125rem/500`, Caption `0.75rem/400`.

## Layout

- **Shell sizes**: `--nav-w: 16.5rem`, `--nav-w-rail: 4.5rem`, `--nav-w-drawer: 20rem`, `--topbar-h: 4rem` (`3.5rem` compact), `--dock-h: 4rem`.
- **Breakpoints**: `480px` (`--bp-sm`), `768px` (`--bp-md`), `1024px` (`--bp-lg`), `1280px` (`--bp-xl`), `1536px` (`--bp-2xl`).
- **Z-index scale**: `--z-sticky: 10`, `--z-popover: 30`, `--z-nav: 40`, `--z-header: 50`, `--z-scrim: 60`, `--z-drawer: 70`, `--z-modal: 80`, `--z-palette: 85`, `--z-toast: 90`.

## Elevation & Depth

Tinted plum shadows (`rgba(28, 12, 43, ...)` in light mode, deeper black alphas in dark mode): `--shadow-xs` through `--shadow-pop`. Cards use hairline `--line` borders with `--shadow-sm` or flat tonal separation on `--ground`.

## Shapes

- **Radii**: `--r-xs: 6px`, `--r-sm: 8px` (controls/inputs), `--r: 10px`, `--r-md: 12px` (segments/panels), `--r-lg: 14px` (cards), `--r-xl: 18px` (modals), `--r-full: 999px` (pills/chips).
- **Control heights**: `--control-h-compact: 2.375rem`, `--control-h: 2.75rem`, `--control-h-spacious: 3.125rem`.

## Components

- **Buttons (`.hr-btn`, `.hr-btn-primary`, `.hr-btn-secondary`, `.hr-btn-sm`)**: `2.75rem` default height, `8px` radius, semantic accent/surface tokens.
- **Cards (`.hr-card`)**: `--surface` background, `1px solid var(--line)`, `--r-lg` (`14px`) radius.
- **Tables (`.hr-table`)**: Clean hairline row dividers, tabular numerals on numeric columns, subtle `--surface-2` hover.
- **Segments & Tabs (`.hr-segment`, `.hr-seg-btn`, `.hr-tabs`)**: Grounded toggle groups using `--surface-2` / `--surface` active contrast.
- **Inputs (`.hr-input`)**: `--line-control` (`#7C609D`) border for WCAG 1.4.11 non-text contrast (`>= 3:1` on both `#EEEEEE` and `#FFFFFF`).

## Do's and Don'ts

- **Do** use semantic CSS variables (`var(--surface)`, `var(--text)`, `var(--line)`) and `.hr-num` for all numeric columns and KPIs.
- **Do** preserve the `App.razor` stylesheet link order and run `node design/check-tokens.cjs` / `node design/check-vars.cjs` after token edits.
- **Don't** hardcode hex colors, `z-index` values, or eyebrows/kickers above headings.
- **Don't** use `#9B7EBD` for control borders (fails 3:1 contrast on `#EEEEEE` ground).
