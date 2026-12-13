# MASTER DESIGN SYSTEM & UI/UX SPECIFICATION
**Codename:** Precision Carbon Flat (V2)
**Target Platforms:** Windows, Linux, iOS (Framework-Agnostic Specification)

---

## 0. DIRECTIVE FOR AI CODING ASSISTANTS (READ FIRST)

When you are instructed to apply this design system to an existing application or use it to build a new feature, you MUST obey the following rules:

1. **PRESERVE ARCHITECTURE & LOGIC:** Do NOT alter business logic, state management, routing, data structures, or the fundamental functional workflow of the existing application unless explicitly asked.
2. **RESTYLE & REFACTOR UI ONLY:** Replace all existing colors, drop shadows, gradients, border radii, font styles, spacing, and icon treatments with the exact specifications defined in this document.
3. **100% FLAT DESIGN (ZERO SHADOWS):** Immediately strip all `box-shadow`, `drop-shadow`, `elevation`, glassmorphism (`backdrop-filter`), and color gradients (`linear-gradient`, `radial-gradient`) from UI elements. Visual hierarchy is achieved strictly through **neutral grayscale surface stepping** and **crisp `1px solid` borders**.
4. **ZERO BLUE TINT IN GRAYS:** Never use slate, cool gray, or blue-tinted grays (like Tailwind `slate-*` or `gray-*`). Use strictly neutral carbon/zinc grays (`R = G = B`) so the blue brand accents stand out with clinical clarity.
5. **SUPPORT DARK & LIGHT MODE:** Always implement theme variables/tokens for both Dark Mode and Light Mode as specified in Section 1.

---

## 1. COLOR TOKENS (SINGLE SOURCE OF TRUTH)

Map these exact hex values to the target framework's theming system (e.g., CSS Custom Properties, Tailwind Config, Flutter `ThemeData`, SwiftUI `Color` Assets, Qt StyleSheets, or WinUI ResourceDictionaries).

### 1.1 Neutral Surfaces & Backgrounds (0% Blue Saturation)
| Token Name | Semantic Role | Dark Mode (Hex) | Light Mode (Hex) |
| :--- | :--- | :--- | :--- |
| `bg-base` | Main application window / screen background | `#121212` | `#F5F5F5` |
| `bg-surface` | Cards, panels, sidebars, bottom bars, containers | `#1A1A1A` | `#FFFFFF` |
| `bg-elevated` | Hover states, input fields, code blocks, table headers | `#242424` | `#EBEBEB` |
| `bg-active` | Pressed states, selected row background | `#2E2E2E` | `#E0E0E0` |
| `border-subtle` | Standard `1px solid` container & hairline dividers | `#2E2E2E` | `#DFDFDF` |
| `border-default` | Input borders, interactive card borders | `#333333` | `#D4D4D4` |
| `border-strong` | Focused inputs (non-accent), active panel borders | `#484848` | `#B8B8B8` |

### 1.2 Brand & Accent Colors (Deep, Saturated, Flat)
| Token Name | Semantic Role | Dark Mode (Hex) | Light Mode (Hex) |
| :--- | :--- | :--- | :--- |
| `brand-navy` | Primary buttons, active structural containers, headers | `#152C6B` | `#12265E` |
| `brand-navy-hover` | Hover state for `brand-navy` elements | `#1E3B8A` | `#1A347D` |
| `accent-blue` | Active toggles, links, focus rings, primary chart lines | `#0284C7` | `#0369A1` |
| `accent-blue-muted` | Subtle background tint for active navigation items | `#0D2538` | `#E0F2FE` |
| `highlight-orange` | **Focal Point:** Key badges, live indicators, alerts, CTAs | `#D9530F` | `#C2410C` |
| `highlight-orange-muted` | Background fill for orange warning/highlight badges | `#2E160B` | `#FFEDD5` |

### 1.3 Typography & Iconography Colors
| Token Name | Semantic Role | Dark Mode (Hex) | Light Mode (Hex) |
| :--- | :--- | :--- | :--- |
| `text-primary` | Main headings, body text, primary data values | `#F0F0F0` | `#141414` |
| `text-secondary` | Subheadings, secondary labels, table cells | `#B0B0B0` | `#424242` |
| `text-muted` | Timestamps, placeholders, disabled text, captions | `#8E8E8E` | `#666666` |
| `text-on-brand` | Text placed directly on `brand-navy`, `accent-blue`, or `highlight-orange` | `#FFFFFF` | `#FFFFFF` |

### 1.4 Semantic Status Colors (Flat & Muted-Tone)
| Token Name | Semantic Role | Dark Mode (Hex) | Light Mode (Hex) |
| :--- | :--- | :--- | :--- |
| `status-success` | Passing builds, online indicators, positive metrics | `#10B981` | `#059669` |
| `status-warning` | Non-critical warnings, pending states (uses Brand Orange) | `#D9530F` | `#C2410C` |
| `status-error` | Critical failures, destructive actions, offline status | `#EF4444` | `#DC2626` |

### 1.5 Color Usage Ratio (The 85 / 12 / 3 Rule)
* **85% Neutral Grayscale:** Backgrounds, cards, tables, borders, and typography.
* **12% Blues (`brand-navy` & `accent-blue`):** Structural anchoring, primary buttons, active states, and data visualizations.
* **3% Focal Orange (`highlight-orange`):** Reserved strictly for high-priority attention (active status dots, critical badges, unread counters, or primary focal triggers). Never overuse orange for large background areas unless highlighting an urgent active card.

---

## 2. GEOMETRY, BORDERS & ELEVATION

This design language rejects soft, rounded consumer aesthetics and 3D depth in favor of sharp, technical precision.

* **Shadows / Elevation:** `NONE` (`0px 0px 0px transparent`, `elevation: 0`). Never use drop shadows on cards, buttons, dropdowns, or icons.
* **Gradients:** `NONE`. Every surface, button, badge, and icon uses 100% solid flat color fills.
* **Borders:** Every card, panel, input field, and button is defined by a crisp **`1px solid`** border (`border-default` or `border-subtle`).
* **Corner Radii (Tight & Technical):**
  * `radius-xs`: **`3px`** — Checkboxes, small status tags, inline code blocks.
  * `radius-sm`: **`4px`** — Buttons, text inputs, select dropdowns, badges, segmented controls.
  * `radius-md`: **`6px`** — Cards, dashboard panels, metric containers, list groups.
  * `radius-lg`: **`8px`** — Modals, dialogs, command palettes, popovers.
* **Spacing Grid:** Strictly adhere to a **4px base unit** (`4px`, `8px`, `12px`, `16px`, `24px`, `32px`).
  * Internal Card Padding: `16px` (Desktop) / `12px`–`16px` (Mobile).
  * Gap between Dashboard Cards: `12px` or `16px`.

---

## 3. TYPOGRAPHY

Clean, legible, technical hierarchy with explicit distinction between UI labels and data/code.

* **UI Sans-Serif Stack:** `'Inter'`, `-apple-system`, `'SF Pro Text'` (iOS), `'Segoe UI Variable'` (Windows), `'Cantarell'` / `'Ubuntu'` (Linux), `sans-serif`.
* **Monospace Stack (Crucial for Developer & Productivity Data):** `'JetBrains Mono'`, `'Fira Code'`, `'SF Mono'`, `'Cascadia Code'`, `monospace`.
  * *Rule:* Always apply the monospace font stack to logs, IP addresses, hashes, timestamps, version numbers, IDs, code snippets, and tabular numeric metrics. Use `font-variant-numeric: tabular-nums` on all numbers.
* **Type Scale & Weights:**
  * **App / View Title:** `18px`–`20px`, `font-weight: 600` (SemiBold), letter-spacing `-0.01em`, color `text-primary`.
  * **Section / Card Header:** `11px`–`12px`, `font-weight: 600`, **UPPERCASE**, letter-spacing `0.06em`, color `text-muted`.
  * **Body / List Item Primary:** `13px`–`14px`, `font-weight: 500` (Medium) or `400` (Regular), color `text-primary`.
  * **Secondary / Meta Text:** `12px`, `font-weight: 400`, color `text-muted`.
  * **KPI / Large Metric Value:** `22px`–`28px`, `font-weight: 600`, `tabular-nums`, color `text-primary`.

---

## 4. COMPONENT STYLING RULES

When restyling existing UI components, transform them to match these exact patterns:

1. **Buttons:**
   * **Primary Button:** Background `brand-navy` (`#152C6B`), border `1px solid #25469E`, text `#FFFFFF`, `font-weight: 500`, `border-radius: 4px`, padding `6px 12px`, no shadow.
   * **Accent / Action Button:** Background `accent-blue` (`#0284C7`), text `#FFFFFF`, `border-radius: 4px`, no shadow.
   * **Secondary / Outline Button:** Background `bg-elevated`, border `1px solid border-default`, text `text-primary`, `border-radius: 4px`.
2. **Cards & Panels:**
   * Background `bg-surface`, border `1px solid border-default`, `border-radius: 6px`, box-shadow `none`.
   * Header inside card separated by a `1px solid border-subtle` bottom divider if needed, or clean `12px` spacing.
3. **Switches / Toggles:**
   * **Active (On):** Track fill `accent-blue` (`#0284C7`), thumb `#FFFFFF`.
   * **Inactive (Off):** Track fill `bg-elevated`, border `1px solid border-default`, thumb `text-muted`.
4. **Badges & Pills:**
   * Rectangular with `border-radius: 4px` (avoid fully rounded `9999px` pills unless strictly necessary for counters).
   * **Warning / Highlight Badge:** Solid fill `highlight-orange` (`#D9530F`) with `#FFFFFF` text, OR muted fill `highlight-orange-muted` with `1px solid highlight-orange` border and orange text.
   * **Active / Info Badge:** Solid fill `accent-blue` (`#0284C7`) with `#FFFFFF` text.
5. **Status Dots (List Indicators):**
   * Every service row, task item, or status line should use a crisp `8px × 8px` solid circle (`border-radius: 50%`, no glow, no shadow):
     * `accent-blue` for active/normal running processes.
     * `highlight-orange` for attention, pending action, or warning.
     * `text-muted` for inactive/disabled.
6. **Charts, Gauges & Progress Bars:**
   * Track background: `bg-elevated`.
   * Primary data fill / line: `accent-blue` (`#0284C7`).
   * Secondary / comparison fill: `brand-navy` (`#152C6B`).
   * Threshold / Peak / Alert marker: `highlight-orange` (`#D9530F`).
   * Area fills under line charts must use a flat low-opacity tint (`rgba(2, 132, 199, 0.15)`) rather than complex multi-stop gradients.

---

## 5. PLATFORM ADAPTATION RULES (WINDOWS, LINUX, iOS)

While colors, typography, and flat geometry remain 100% identical across platforms, adapt the ergonomic layout as follows:

* **Desktop (Windows & Linux):**
  * **Navigation:** Left vertical sidebar (`width: 200px–240px`), background `bg-base` or `bg-surface`, separated by a `1px solid border-default` vertical line.
  * **Active Sidebar Item:** Background `bg-elevated` (or `accent-blue-muted`), left indicator bar `3px solid accent-blue`, text `text-primary`, icon `accent-blue`.
  * **Density:** Compact and information-dense (`32px–36px` row heights, `28px–32px` button heights). Support clear `:hover` states (`bg-elevated`) and `:focus-visible` outlines (`1px solid accent-blue`).
* **Mobile (iOS):**
  * **Navigation:** Replace the left sidebar with a fixed **Bottom Tab Bar** (`bg-surface`, top border `1px solid border-default`, no blur/shadow). Active tab icon and label use `accent-blue`.
  * **Touch Targets:** Minimum interactive tap area of `44pt × 44pt`. Increase list row heights to `44pt–52pt`.
  * **Layout:** Stack dashboard bento cards vertically in a 1-column or 2-column grid with `12pt` gaps. Respect iOS Safe Area insets.

---

## 6. IN-APP ICONS & APP LOGO / ICON SPECIFICATION

Whenever generating SVG icons in code, replacing icon sets, or generating new App Icons/Logos, strictly enforce these visual rules:

### 6.1 In-App UI Icons (Navigation, Toolbars, Actions)
* **Style:** Crisp 2D vector line icons (e.g., Lucide, Tabler Icons, or Phosphor Regular/Bold) with a consistent `1.5px` or `1.75px` stroke width.
* **Coloring:** Default state is `text-muted` (`#8E8E8E` Dark / `#666666` Light). Active state is `accent-blue` (`#0284C7`) or `text-primary`.
* **Notification / Live Overlay:** When an icon has an active alert or unread state (e.g., a bell icon or status icon), overlay a prominent, solid flat `highlight-orange` (`#D9530F`) circle (`6px–8px` diameter) at the top-right corner.

### 6.2 App Icon & Product Logo Construction (SVG or Image Generation)
Every application in this product suite shares a unified "Family Signature" for its App Icon and Logo:

1. **Container Base (For Desktop & SVG App Logos):**
   * A flat dark carbon square with reduced, tight corner rounding (`border-radius: ~18%` of total icon size, much sharper than a standard iOS squircle).
   * Fill color: `#1C1C1C` (Flat Carbon Gray).
   * Inner border: `1px` or `2px` solid `#333333` inset border.
   * **Zero drop shadows, zero 3D bevels, zero glossy overlays.**
2. **Central Symbol Geometry:**
   * Constructed from simple, bold, flat 2D geometric shapes representing the tool's function (e.g., terminal prompt `>_`, database cylinders, analytics line chart, checklist bars, network nodes).
   * Coloured exclusively in a two-tone blue hierarchy:
     * Primary symbol shapes: **Steel Accent Blue (`#0284C7`)**
     * Secondary/structural symbol shapes: **Deep Navy Blue (`#152C6B`)**
   * **Zero shadows behind the symbol inside the icon.**
3. **The Mandatory "Signature Orange Focal Point" (20% Enlarged Rule):**
   * Every single app icon MUST include **exactly one prominent, enlarged focal element in Deep Signal Orange (`#D9530F`)**—scaled approximately **20–25% larger/bolder** than standard detail lines so it is immediately visible even at `16×16px` taskbar sizes.
   * *Examples:* The period/cursor dot in a terminal icon (`>_•`), the peak node dot on an analytics chart, the active checkbox core in a task app, or the status LED slots on a database stack.

### 6.3 Master Image Generation Prompt Template (For New App Icons)
If using an image generator to create a new app icon for this suite, use this exact prompt template and only replace `[INSERT SYMBOL DESCRIPTION]`:

> **Prompt:** `Minimalist flat 2D vector app icon on a dark carbon gray background (#121212). The icon container is a flat dark charcoal square (#1C1C1C) with tight, slightly rounded corners (18% border radius) and a crisp thin neutral gray border (#333333). Completely flat 2D design, zero drop shadows, zero 3D depth, zero gradients. Inside the icon is a clean geometric symbol of [INSERT SYMBOL DESCRIPTION, e.g., a code brackets symbol / a server stack / a time tracker]. The main geometric shapes are colored in solid flat deep steel blue (#0284C7) and deep navy blue (#152C6B). Include exactly one prominent, enlarged focal accent element (20% larger for high visibility) in solid deep burnt orange (#D9530F). Technical, serious, Swiss grid precision aesthetic.`

---

## 7. READY-TO-COPY CSS / TAILWIND VARIABLES SNIPPET

For web-based frameworks (React, Vue, Svelte, Tauri, Electron, Next.js), inject these root variables directly:

```css
:root, [data-theme="light"] {
  --bg-base: #F5F5F5;
  --bg-surface: #FFFFFF;
  --bg-elevated: #EBEBEB;
  --bg-active: #E0E0E0;
  --border-subtle: #DFDFDF;
  --border-default: #D4D4D4;
  --border-strong: #B8B8B8;

  --brand-navy: #12265E;
  --brand-navy-hover: #1A347D;
  --accent-blue: #0369A1;
  --accent-blue-muted: #E0F2FE;
  --highlight-orange: #C2410C;
  --highlight-orange-muted: #FFEDD5;

  --text-primary: #141414;
  --text-secondary: #424242;
  --text-muted: #666666;
  --text-on-brand: #FFFFFF;

  --status-success: #059669;
  --status-warning: #C2410C;
  --status-error: #DC2626;

  --radius-xs: 3px;
  --radius-sm: 4px;
  --radius-md: 6px;
  --radius-lg: 8px;
}

[data-theme="dark"] {
  --bg-base: #121212;
  --bg-surface: #1A1A1A;
  --bg-elevated: #242424;
  --bg-active: #2E2E2E;
  --border-subtle: #2E2E2E;
  --border-default: #333333;
  --border-strong: #484848;

  --brand-navy: #152C6B;
  --brand-navy-hover: #1E3B8A;
  --accent-blue: #0284C7;
  --accent-blue-muted: #0D2538;
  --highlight-orange: #D9530F;
  --highlight-orange-muted: #2E160B;

  --text-primary: #F0F0F0;
  --text-secondary: #B0B0B0;
  --text-muted: #8E8E8E;
  --text-on-brand: #FFFFFF;

  --status-success: #10B981;
  --status-warning: #D9530F;
  --status-error: #EF4444;
}

/* Global Flat Reset */
*, *::before, *::after {
  box-shadow: none !important;
  text-shadow: none !important;
}
```