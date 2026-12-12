---
trigger: model_decision
description: TailorFit colours, fonts, spacing and status colours. Read before building or restyling any screen, widget, component or stylesheet in mobile-flutter or web-react.
---

# TailorFit design tokens

Sources of truth, in order:
1. Customer mobile screens: TailorFit Figma, `Mobile` page (https://www.figma.com/design/nrd1ZlQRbDktCSdweBF02k/TailorFit).
2. Brand kit: `assets/brand/TailorFit-Logo-Kit/` (README.txt and the guidelines PDF).
3. Tailor, rider and admin screens: `assets/brand/tailorfit-ecosystem-design.html`.

If Figma and this file disagree, Figma wins for customer screens: say so in the PR and update this file in the same PR.

## Brand colours

| Token | Hex | Use |
|---|---|---|
| Oxblood | `#4A1424` | Primary brand, app bars, dark headers, primary buttons |
| Oxblood deep | `#340C18` | Pressed states, deepest headers |
| Oxblood soft | `#642135` | Hover on oxblood, secondary dark surfaces |
| Champagne | `#D9BC82` | Gold text, icons and buttons on oxblood or dark surfaces only |
| Champagne soft | `#EFE1C2` | Selected chips, soft gold fills on ivory |
| Gold | `#A47E3B` | Gold CTAs, links and accents on ivory or white surfaces |
| Gold hover | `#8C6A2E` | Pressed or hover gold |
| Ivory | `#F6EFE4` | Page background |
| Ivory card | `#FFFDF9` | Cards, inputs, sheets |
| Ivory muted | `#EDE3D3` | Disabled fills, skeletons, dividers on cards |
| Ink | `#231418` | Body text |
| Ink muted | `#6C5A60` | Secondary text, captions |
| Border | `#E4D8C7` | Card and input borders |

Rules:
- Champagne never sits on ivory or white (too little contrast). Use Gold there.
- Gold never sits on oxblood. Use Champagne there.
- Text on oxblood is Ivory or Champagne.

## Status colours

| Token | Text / icon | Background |
|---|---|---|
| Success | `#1E7A4C` | `#E7F5EE` |
| Warning | `#B26A00` | `#FEF3DF` |
| Danger / error | `#B42334` | `#FCE8EB` |
| Info | `#255899` | `#E8F1FC` |

Status values come from the ecosystem blueprint. The Flutter app currently uses older values (`success #1F6B46`, `error #9B1C1C`) and the admin portal has its own ad-hoc shades. Task DS01 lines them up; until then, use the existing tokens rather than adding new hex values.

## Type

- Headings and display: **Bodoni Moda** (600 to 700).
- UI and body: **Inter** (400 to 600).
- Monospace (ids, codes in admin only): system monospace.
- Flutter: `AppTextStyles.display / heading / body` from `lib/shared/themes/app_text_styles.dart`. Don't call `GoogleFonts` or set `fontFamily` in a feature.
- Web: `h1, h2, h3` already use Bodoni Moda in `brand.css`; everything else inherits Inter.

## Shape and spacing

- Radius: inputs 12, cards 16 (Flutter), admin cards 14.
- Shadow (web): `0 8px 28px rgba(74, 20, 36, 0.08)`.
- Spacing on a 4-point grid (4, 8, 12, 16, 24, 32).

## Where the tokens live

- Flutter: `AppColors` (`lib/shared/themes/app_colors.dart`), `AppTextStyles`, `AppTheme`. Use `Theme.of(context)` or these classes. No `Color(0x...)`, `Colors.red` and so on in feature code; scrims may use `Colors.black` with alpha.
- Admin portal: `web-react/src/styles/brand.css` `--tf-*` variables. No raw hex in `portal.css` or components for new work.
- Loading: `RingTLoader` (Flutter) and the `tfRingSpin` ring (web), never a stock spinner.
