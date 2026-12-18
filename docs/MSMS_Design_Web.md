# MSMS — Web Design System

24/10/2026 · V1.4 · Trần Đức Kiên

**Audience: coding agents.** Companion to `MSMS_Dev_Conventions.md` (§4 = display dictionary) and Business Specification V3.

**Binding rules for any agent implementing web UI:**
1. Never hard-code a hex value in a component. Import from `shared/lib/tokens.ts`.
2. All user-visible strings are Vietnamese and come from `shared/lib/labels/`. Code identifiers stay English.
3. Ant Design is the only component library. Do not add a second one. Do not add Tailwind.
4. **One UI, many authors.** Build screens only from the shared components in §12. Never write a per-screen version of something that exists there, never set `style={{ width|marginBottom }}` on a shared control, and if a pattern is missing, add it to `shared/` (and §12) instead of copying it into a feature.
5. If a requirement here conflicts with `MSMS_Dev_Conventions.md`, that file wins — stop and report the conflict.

---

## 1. Design intent

Emerald leads; the page stays light and airy. Five adjectives: **fresh · layered · structured · precise · warm.** Character comes from tinted surfaces, rhythm, a notched sider and a small supporting palette — never from decorative icons or ornaments.

| Do | Don't |
| --- | --- |
| Cool-white page (`bg`) with a **soft aqua sky and low green hills** behind the content; content in **white cards** (radius 20, hairline border, very soft shadow) | Bare black text on one flat white sheet; cream or beige backgrounds; heavy decoration |
| **Solid emerald sider** (light at the bottom) flush to the left edge with a rounded right edge; the selected item is a **notched tab** that melts into the page | White or dark sider; a tab that jumps |
| Every page opens with a large **title block** on the page background: title, multi-tone summary chips, actions | A boxed banner around the title |
| **Lists are rows of separate white cards** (radius 16, 10 apart), not a ruled grid | Dense ruled tables |
| **One main color (emerald) plus four supporting tones** (sky, violet, amber, teal; coral only for danger) used in small doses: stat icons, chips, avatars, chart bars, calendar leaves | A rainbow, saturated blocks, or tones on large surfaces |
| A Bảng điều khiển screen has **at most one tinted panel** (pale mint → white, dark text); Trang chủ has no tinted panel (its sky panel follows the time of day, the three cards are white) | Solid dark-green blocks; several tinted panels competing; a page that is all green |
| Icons where they do a job: menu, buttons, row actions, and the tinted icon chip on a stat tile | Decorative circles and orbs |
| **Amber is the marker color** — "you are here / happening now / needs attention" — and the tone of the "Đang diễn ra" pill | Amber for buttons or links |

Rough proportion: 60% white and cool-white surfaces, 30% emerald, 10% supporting tones.

---

## 2. Color tokens

### 2.1 Brand and ink

| Token | Hex | Usage |
| --- | --- | --- |
| `green50` | `#EEFBF3` | Selected table row, code chips, timetable day column, icon-button hover |
| `green100` | `#D8F6E3` | Section chip, timetable subject tint |
| `green200` | `#B2EDC8` | Hover border of a list row, selected-row border, login art panel |
| `green300` | `#83DDA6` | Hover border of the account chip, login hover border |
| `green500` | `#47C987` | Brand wordmark, active status dot, progress ring, selected-row bar, account avatar, selected filter segment, focus ring color |
| **`green600`** | **`#2DB872`** | **Primary button fill, links, selected sider icon** |
| `green700` | `#1D8E55` | Selected sider text, "Xem →" links, clock, status text |
| `green800` | `#17744A` | Section-chip text, code-chip text, text on light green gradients |
| `ink` | `#12353A` | KPI numbers, floating action bar |

**Rule:** solid fills use `green600` (white text ≈ 3.6:1 on a bold 14px button). Never fill a button with `green500`.

### 2.2 Amber — the marker

The amber dot of the `msms.` wordmark is promoted to a system-wide marker. It means exactly one thing: **"here / now / needs attention"**.

| Token | Hex | Usage |
| --- | --- | --- |
| `amber` | `#F2A93B` | Dots: current period on the timeline, attention KPI; selected count on the floating bar |
| `amberInk` | `#9A5B05` | Text on light backgrounds when amber must be read ("Đang diễn ra", attention KPI value) |
| `amberSoft` | `#FDF1DC` | Pill background behind `amberInk` text ("Đang diễn ra"); halo of the current-period dot |

`logoDot` (`#F5B75C`) belongs to the `msms.` wordmark only; never reuse it as a decorative full stop elsewhere. Never use amber for buttons or links.

### 2.2b Supporting accents

Six accents — `green`, `sky`, `violet`, `amber`, `teal`, `coral` (`*Fg` / `*Bg` pairs in `tokens.ts`, exposed as `accent`) — add variety around the mint-jade core. They tell things apart; they do not tag modules.

| Where | How |
| --- | --- |
| Timetable grid | one accent per subject (§9.1) |
| Stat strip (§8.6) | four pastel tiles in one strip, one tone each, no icons |
| Person avatars (§8.2b) | tone chosen by a hash of the name, so a person keeps one color everywhere |
| Bảng điều khiển bars and rings | one colour per state: ổn `green600`, cần nhắc `amber`, thấp `coralFg`, chưa có dữ liệu `disabled` |
| Trang chủ holiday | the nearest holiday as a 64px countdown number, the rest as hairline rows |

`coral` is reserved for danger and subject variety; do not use it for decoration. Accents sit on small surfaces only (chips, icon tiles, bars) in their pale `*Bg` fill with the `*Fg` ink.

### 2.3 Neutrals

| Token | Hex | Usage |
| --- | --- | --- |
| `bg` | `#F4FCF7` | Page background (the sky-and-hills backdrop sits on it) and the selected sider tab |
| `surface` | `#FFFFFF` | Cards, list rows, bento tiles, modals, inputs |
| `sunken` | `#F1F8F4` | Inset areas (logo box, timetable header), command-palette key cap |
| `border` | `#E6EDF0` | Card and row borders |
| `borderStrong` | `#D6E0E5` | Input outlines, timetable frame |
| `borderMint` | `#D0EFDC` | Mint hairlines on tinted surfaces |
| `fieldBorder` | `#D6E0E5` | Login input outline (§6.0) |
| `tableHeaderBg` | `#F4FCF7` | Sticky list-header strip (same as `bg`) |
| `rowHoverBg` | `#F2FBF5` | List row hover |
| `hoverBg` | `#E6F4EC` | Header button hover, segmented track, empty timetable cell hover |
| `limeSoft` | `#D9F4B8` | Pale lime tail of the page backdrop and login gradient (never a fill for text, buttons or status) |
| `aqua` | `#8CF4D2` | Top of the login art panel's sky |
| `meadow1`–`meadow3` | `#A6E39A` / `#5CC477` / `#1F9A55` | Far, middle and near hills of the login art panel; `meadow3` is dark enough for the white wordmark |
| `neutralBg` | `#EEF4F1` | Inactive avatars, "Tiếp theo" pill, empty progress track |
| `text1` | `#13292B` | Headings, body text, values |
| `text2` | `#51666A` | Labels, descriptions |
| `text3` | `#8A9DA2` | Placeholder, meta, list column headers |
| `disabled` | `#C2CDD1` | Disabled fg |
| `danger` | `#D64535` | Destructive button fill |

### 2.4 Status palette

Conventions §4.4 says "green = active". Green is also the brand color, so a status and a button could look alike.

**Resolution — enforce by shape:**
- Status = **tag** (radius 8, height 26) with a solid mid-tone fill, a 14px group icon and 12/600 white text. No border.
- Button = solid fill or outline, radius 12 (never a pill).

Map every status label from Conventions §4.4 to exactly one of these five groups:

| Group | Text | Background | Vietnamese labels in this group |
| --- | --- | --- | --- |
| `active` | `#FFFFFF` | `#1F9D5C` | Đang hoạt động · Đã xếp lịch · Sẵn dùng · Đã phát hành · Đã duyệt · Đã giao · Đang học · Đã đăng · Có mặt |
| `pending` | `#FFFFFF` | `#C26A0A` | Chờ duyệt · Chờ xử lý · Chờ đổi mật khẩu |
| `neutral` | `#FFFFFF` | `#64787D` | Nháp · Đã ẩn · Chưa điểm danh · Đã rút · Đã đóng · Không nộp · Ngừng hoạt động |
| `danger` | `#FFFFFF` | `#D0392B` | Đã hủy · Đã khóa · Lỗi · Đã từ chối · Vắng không phép · Đã chuyển trường |
| `info` | `#FFFFFF` | `#2F7BD6` | Sinh tự động · Chỉnh tay · Muộn · Vắng có phép · Đã tốt nghiệp |

`Vắng có phép` is deliberately **not** in `danger` — an excused absence is not a fault.

Implement as a single `statusGroup(enumValue): BadgeGroup` function next to `labels.ts`. No per-screen mapping.

---

## 3. Typography

One family: **Be Vietnam Pro**, fallback `Inter, system-ui, sans-serif`, weights 400 / 500 / 600 / 700 (700 only for titles and large numbers: page titles, the greeting, KPI and stat-tile numbers, the progress ring, the clock, the semester name, calendar-leaf day numbers, stat-chip numbers). The one exception is the brand wordmark (§3.1).

| Role | Size / Line | Weight |
| --- | --- | --- |
| Accent-tile number | 56 / 64, letter-spacing −0.03em | 700 |
| KPI number | 36 / 44, letter-spacing −0.03em | 700 |
| Page title | 32 / 40, letter-spacing −0.025em | 700 |
| Greeting (Trang chủ) | 34 / 42, letter-spacing −0.02em | 700 |
| Card title | 16 / 24 | 600 |
| Modal, drawer title | 18 | 600 |
| Body, table cell | 14 / 22 | 400 |
| Form label, section line | 13 / 20 | 500–600 |
| Table header | 12 / 18 | 600 |
| Sider group label | 11 / 16, uppercase, letter-spacing .08em | 600 |
| Caption, meta | 12 / 18 | 400 |

Table headers are sentence case. The only uppercase text in the app is the sider group label.

### 3.1 Brand wordmark (the MSMS logo)

**One logo for the whole product — web and mobile.** It is the text `msms.`, drawn with type, never an image file.

| Part | Spec |
| --- | --- |
| Font | **Montserrat**, Latin subset only, weights 700 and 300. Used for the logo and nowhere else |
| First "ms" | weight 700 |
| Second "ms" | weight 300 |
| Dot | weight 700, amber `logoDot` (`#F5B75C`) |
| Tracking / leading | letter-spacing −0.05em, line-height 1 |
| `tone="green"` | text `green500` — on white or pale backgrounds |
| `tone="white"` | text `surface` — on green backgrounds (sider, login art panel, mobile header); the dot stays amber |

Rules: render it only through `shared/components/BrandLogo.tsx` (`tone`, `size` = font-size in px). Never export it as PNG/SVG, recolor it, change the weights, add a tagline or the school name beside it, or typeset it in Be Vietnam Pro. Standard sizes: sider 34, collapsed sider 18, login 104. The school's own logo and name (SCH-07) are a separate identity and never replace the wordmark.

**Rule:** any column containing numbers, scores, times, or codes sets `font-variant-numeric: tabular-nums`. Without it columns jitter while scrolling.

---

## 4. Spacing, radius, elevation

**Spacing scale (px):** `4 · 8 · 12 · 16 · 24 · 32 · 48`. Values outside this scale are not allowed.

| Radius | px | Applies to |
| --- | --- | --- |
| `xs` | 6 | Code chips, small tags |
| `sm` | 8 | Small AntD parts (tags, small controls), icon button, sider icon tile |
| `md` | 12 | Input, select, button, sider item, timetable frame, calendar leaf, login fields, inline alert, stat icon chip |
| `lg` | 16 | List rows, modals |
| `xl` | 20 | Cards (AntD Card), bento tiles, the notched tab, empty list frame |
| 32 | — | The sider's right edge (top and bottom corners) |
| `pill` | 999 | Avatar, account chip, search pill, filter controls, primary-filter segments, key caps |

| Shadow | Value |
| --- | --- |
| `card` | `0 1px 2px rgba(16,42,48,.04), 0 6px 20px rgba(16,42,48,.05)` — cards, bento tiles, account chip |
| `lift` | `0 2px 4px rgba(16,42,48,.04), 0 14px 32px rgba(16,42,48,.10)` — clickable tile on hover |
| `pop` | `0 8px 28px rgba(16,40,32,.12)` — dropdowns, chart tooltip |
| `modal` | `0 16px 48px rgba(16,40,32,.18)` — modals, floating action bar |
| `float` | `0 24px 64px rgba(8,52,38,.28)` — only the login card on the green login page (§6.0) |

Primary buttons carry `0 6px 16px rgba(10,156,119,.28)`. The sider has no shadow, so the notched tab stays seamless with the page.

---

## 5. Token implementation

`web/src/shared/lib/tokens.ts` exports plain objects; `app/cssVars.ts` pushes them to CSS variables (`--c-*`, `--radius-*`, `--shadow-*`, `--grad-*`, `--focus-ring`) and `app/antdTheme.ts` feeds AntD's `ConfigProvider`. Nothing else reads raw hex.

```ts
// web/src/shared/lib/tokens.ts (shape — see the file for every value)
export const color = {
  green50…green800, ink,                                         // §2.1
  amber, amberInk, amberSoft,                                    // §2.2
  coralFg/Bg, amberFg/Bg, skyFg/Bg, violetFg/Bg, tealFg/Bg,      // §2.2b (also read through `accent`)
  bg, surface, sunken, border, borderStrong, borderMint, fieldBorder,
  text1, text2, text3, logoDot, limeSoft, aqua, meadow1…3, disabled, danger,
  tableHeaderBg, rowHoverBg, hoverBg, neutralBg,
  onGreenHover, onGreenMuted, onGreenLine,                       // text and overlays on green
} as const;
export const radius = { xs: 6, sm: 8, md: 12, lg: 16, xl: 20, pill: 999 } as const;
export const accent = { green|coral|amber|sky|violet|teal: { fg, bg } };                         // §2.2b
export const shadow = { card, lift, pop, modal, float } as const;    // §4
export const gradient = {
  sider:  'linear-gradient(175deg, #1CAA64 0%, #2CBC74 55%, #50CD8C 100%)',                 // deeper than every other green surface; deepest at the top (brand, labels)
  accent: 'linear-gradient(135deg, #E5F9EC 0%, #F1FCF5 100%)',   // tinted tile (pale mint)
  authPage: 'linear-gradient(160deg, #86F2CF 0%, #A9F0C4 50%, #D2F4B2 100%)', // login only
} as const;
export const badgeColor = { active|pending|neutral|danger|info: { fg, bg } };   // §2.4
export const fontFamily = "'Be Vietnam Pro', Inter, system-ui, sans-serif";
```

```ts
// web/src/app/antdTheme.ts (essentials)
token: {
  colorPrimary: color.green600, colorLink: color.green600, colorError: color.danger,
  colorBgLayout: color.bg, colorBgContainer: color.surface,
  colorBorder: color.borderStrong, colorBorderSecondary: color.border, colorSplit: color.border,
  colorText: color.text1, colorTextSecondary: color.text2, colorTextTertiary: color.text3,
  borderRadius: radius.md, borderRadiusLG: radius.lg, borderRadiusSM: radius.sm,
  fontFamily, fontSize: 14, controlHeight: 38, wireframe: false,
},
components: {
  Table:  { headerBg: 'transparent', headerColor: color.text2, rowHoverBg: color.sunken, cellPaddingBlockMD: 14, cellPaddingInlineMD: 12 },
  Layout: { siderBg: 'transparent', headerBg: 'transparent', bodyBg: color.bg },
  Menu:   { itemSelectedBg: color.surface, itemSelectedColor: color.green700, itemHeight: 46, subMenuItemBg: 'transparent' },
  Card:   { paddingLG: 24, headerFontSize: 16, headerHeight: 56 },
  Button: { primaryShadow: 'none', defaultShadow: 'none', dangerShadow: 'none', fontWeight: 600, paddingInline: 18 },
  Modal:  { titleFontSize: 18, titleColor: color.text1 },
  Progress:  { defaultColor: color.green500, remainingColor: color.neutralBg },
  Segmented: { trackBg: color.hoverBg, itemSelectedBg: color.surface, itemSelectedColor: color.green700, itemColor: color.text2 },
},
```

Global CSS (`index.css`) sets every AntD Card to radius `xl`, a 1px `border` and shadow `card`, with 600 `text1` titles.

Wrap the app with `<ConfigProvider theme={antdTheme} locale={viVN}>` and call `dayjs.locale('vi')` once in `app/`.

---

## 6. Layout shell

```
 ┌─ Sider 256 ───────┐                                                                    ( K Trần Đức Kiên ▾ )
 │ msms.             │
 │ TỔNG QUAN         │  • Hồ sơ                                                 [Tải mẫu][Import][+ Thêm cán bộ]
 │ ⌂ Trang chủ       │  Cán bộ
 │ QUẢN LÝ           │  Mô tả…
 │ ⚙ Cơ cấu nhà trường ▾ │  ( 4 cán bộ … )
 │ 👤 Hồ sơ         ▴ │
 │  ┆ Cán bộ  ◀tab ╮ │  [Đang hoạt động|Tất cả] (Tìm…)(Tìm kiếm) (Phân hiệu ▾) (Tổ ▾) …
 │  ┆ Trách nhiệm   │
 │ HỆ THỐNG          │    Họ và tên    Ngày sinh …                                       Thao tác
 │ 🛡 Tài khoản      │  ╭──────────────────────────────────────────────────────────────────────╮
 │                   │  │ (M) Lê Thị Mai   21/07/1980 …          (● Đang hoạt động)   ✎ ⏻  │
 │               «   │  ╰──────────────────────────────────────────────────────────────────────╯
 └───────────────────┘   ~~~ aqua sky at the top, low green hills at the bottom ~~~
```

- The page is a flat `bg` with a **sky-and-hills backdrop**: a fixed full-viewport SVG (`.page-backdrop`, starts at the sider's right edge, `pointer-events: none`, behind all content) holding a vertical `aqua` sky wash (40% at the top fading to 0 by mid-height) and two low hills along the bottom (`meadow1` 35%, `meadow2` 28%) — the same sky-and-meadow language as the login art panel. A 220px mask fades it out toward the sider so the left edge stays flat and the sider tab can melt into it. The sider is flush to the left and top edges; the header (72 high) sits directly on the page — no background, no border.
- Content area: padding 4 top, 32 right, 56 bottom, 20 from the sider; inner max width 1400, centered. Blocks are **white cards** (radius `xl`, 1px `border`, shadow `card`), 16–24 apart; lists are rows of separate cards (§8.2).
- Sider is a **solid emerald panel** (`gradient.sider`; white 14px/500 text is only ~3:1 on it, accepted as a style trade-off — keep text weight ≥ 500), 256 wide (72 collapsed), full viewport height, radius 0 32 32 0, no shadow, sticky. Do not use a dark or white sider.
- On every route change the content fades in and rises 6px (240ms ease-out); off under `prefers-reduced-motion`.

### 6.0 Auth layout (login, forgot password, forced password change)

All pre-login screens use `app/AuthLayout.tsx` — never a bespoke page. No sider/header; one **floating card** centered on a soft green page:

```
 ┌───────────────────────────────────────────────────────────────────┐
 │  ┌─ card: radius 28, shadow float, one piece ──────────────────┐  │
 │  │  form column 456       │  art panel                         │  │
 │  │                        │    sky · hills · trees            │  │
 │  │  Chào buổi sáng        │                                    │  │
 │  │  Đăng nhập để tiếp tục │                                    │  │
 │  │                        │                                    │  │
 │  │  Tên đăng nhập         │                                    │  │
 │  │  [ vd. kientdhs186194 ]│                                    │  │
 │  │  Mật khẩu              │                                    │  │
 │  │  [ Nhập mật khẩu CAPS👁]│                                    │  │
 │  │       Quên mật khẩu?   │                                    │  │
 │  │  [ ██ Đăng nhập ██ ]   │                  msms.  (white,104)│  │
 │  │  © 2026 · caption      │                                    │  │
 │  └─────────────────────────────────────────────────────────────┘  │
 └───────────────────────────────────────────────────────────────────┘
```

- **Page**: `gradient.authPage` — a soft mid green, lighter behind the card and slightly deeper toward the edges; padding 48. Saturated enough to frame the card, never the bright `gradient.sider` green.
- **Card**: max width 1120, min height `min(640px, 100vh − 96px)`, radius 28, shadow `float`, `overflow: hidden`. The white form column and the art panel are **one continuous piece** — no gap, no inner radius between them. Rises in (fade + 16px, 480ms) on load.
- **Form column (left, 456 wide)**: white, padding 48/48/32, everything **left-aligned**, form block vertically centered. No decorative icon, logo or date — the title and plain fields carry the hierarchy.
  - **Title** (`title`): 30/38 weight 600, letter-spacing −0.02em, `text1`. Login: time-of-day greeting from the user's clock ("Chào buổi sáng" before 12h, "Chào buổi chiều" before 18h, else "Chào buổi tối"). Forgot password: "Quên mật khẩu" (step 1), "Đặt lại mật khẩu" (step 2). Forced change: "Đổi mật khẩu".
  - **Subtitle** (`subtitle`): 8 below the title, 14/22 `text2`, one line where possible. Login: "Đăng nhập để tiếp tục"; forgot password step 1: "Nhập tên đăng nhập để nhận mã xác nhận qua email trong hồ sơ", step 2: the neutral sent message (below); forced change: "Đặt mật khẩu mới trước khi tiếp tục". The form starts 32 below.
  - **Labels** sit **above** the field (13/500 `text1`, 8 gap) — never inside it.
  - **Inputs**: AntD `large` via `ConfigProvider componentSize`, height 48, padding 0 16, radius `md`, white with a 1px `fieldBorder` line, 15px text. Hover = `green300` border; focus = `green500` border + 4px `focusRing`; error = `danger` border, message below in 12px. No prefix icons. Placeholders give an example or an instruction, never repeat the label (login: "vd. kientdhs186194" — the BR-03 format — and "Nhập mật khẩu"). Browser autofill is forced back to the white fill and `text1` text so Chrome's blue tint never shows.
  - **Field extra line**: right under a field, 8 gap: an optional 12/18 `text3` note on the left and a 13/500 link button on the right — "Quên mật khẩu?" under the login password, "Mã có hiệu lực 10 phút." + "Gửi lại mã" under the OTP. When the field shows an error, the line keeps 16 below it so it never touches the next label.
  - **Caps Lock**: while typing a password with Caps Lock on, a small "CAPS" pill (11/600, `amberFg` on `amberBg`) appears inside the field, just left of the show-password icon, so the form never shifts.
  - **Submit**: §8.1 primary (`green600`), full width, height 48, 15/600, radius `md`, 8 above it; lifts 1px on hover. While submitting, the button ignores clicks and a thin white bar sweeps along its bottom edge instead of AntD's spinner (login and forgot password; the shared change-password form keeps `loading`).
  - **Caption**: bottom of the column, left-aligned 12px `text3`: "© {year} · Hệ thống quản lý trường học đa phân hiệu".
- **Art panel (right, fills the rest)**: drawn in code as one inline SVG, colors set from CSS tokens — a simple landscape instead of abstract shapes. Sky is a vertical `aqua → limeSoft` gradient; a white sun (58 radius at 80% with a 92 halo at 25%) top-right and two white clouds (92% and 70%) sit in it. Three overlapping hills fill the lower half, far to near: `meadow1`, `meadow2`, `meadow3`; two round trees (`meadow3` crown on a thin trunk) stand on the middle hill at left and two bushes (`meadow2`) on the near hill. The near hill rises toward the right so the wordmark always sits on `meadow3`, dark enough for white text. No animation. The only content is the MSMS wordmark (§3.1, `<BrandLogo tone="white" size={104} />`) at **bottom-right**; its amber dot is the visual full stop of the greeting. No taglines, nav links or stock imagery.
- **Forgot password** (`/forgot-password`, BR-04): one page, two steps, same card. "Quên mật khẩu?" carries the typed username over; every way back to login carries it back, and a successful reset returns to login with a success toast and the username filled in.
  - Step 1: username field + "Gửi mã". Any success moves to step 2 — the screen never says whether the account exists or has an email.
  - Step 2: subtitle "Nếu tài khoản {username} hợp lệ và hồ sơ có email, mã 6 chữ số đã được gửi tới email đó." Fields: "Mã xác nhận" as six 48-high boxes (AntD `Input.OTP`, digits only, numeric keypad; same border/hover/focus/error as inputs, 20/600 centered), "Mật khẩu mới", "Nhập lại mật khẩu mới" (same rules as the change-password form). "Gửi lại mã" is disabled for 60 s after each send and reads "Gửi lại mã sau {n} giây"; resending clears the OTP boxes. Wrong, expired or used-up codes come back from the backend as an `InlineAlert`.
  - Below the form: link buttons "Đổi tên đăng nhập" (back to step 1) and "Quay lại đăng nhập", then a 13/20 `text2` hint: "Không nhận được mã? Kiểm tra thư rác. Hồ sơ chưa có email thì liên hệ quản trị trường để được cấp lại mật khẩu tạm."
- Errors use `InlineAlert` (§8.7) directly above the button. Secondary actions (Đăng xuất, Quay lại đăng nhập…) are link buttons, left-aligned below the form, 24 apart.
- Animations are off under `prefers-reduced-motion`.

### 6.1 Sider — two-level menu

Structure is fixed by Conventions §4.7 (the order of groups never changes). This section fixes only appearance. All text and icons are white on the green panel, top to bottom:

| Element | Spec |
| --- | --- |
| Wordmark | `<BrandLogo tone="white" size={34} />`, left-aligned in a 68px row, padding 24; collapsed: size 18, centered. No school block under it — the school name and logo appear on Trang chủ |
| Group labels | the menu is split into three labelled clusters — **Tổng quan** (Trang chủ, Bảng điều khiển, Bảng tin), **Quản lý** (Danh sách học sinh, Cơ cấu nhà trường, Hồ sơ, Thời khóa biểu, Điểm danh, Bài tập về nhà, Phụ huynh), **Hệ thống** (Quản trị). Label 11/600 uppercase, letter-spacing .08em, 62% white, padding 16/10/6. The menu column has 20 padding on top so the notch of the first item is not clipped. A cluster with no visible group is not rendered. Collapsed: the label becomes a 1px 18%-white divider |
| L1 item | height 44, radius `md`, white icon in a 32×32 tile (radius `sm`, `rgba(255,255,255,.12)` when the group is open), label 14/500, chevron right; hover `rgba(255,255,255,.12)` |
| L2 item | height 38, indent-left 48, long labels truncate with an ellipsis on the label only, **no icon and no bullet**, label 13/400 at 86% white; a 1px vertical line at 22% white joins the items |
| Selected | a **notched tab**: a layer in the page color (`bg`) under the menu, from the item's left (12 inset) to the sider's right edge, radius `xl` on its left corners, with two 20×20 inverted corners above and below its right end so it merges with the page like a folder tab. The menu column runs 2px past the sider's right edge and hides its scrollbar, so no seam shows where tab and page meet. It **slides** (transform + height, 280ms ease-out) to the selected item on navigation and follows groups as they open and close. Text `green700` weight 600, icon `green600`. When the selected item's group is closed (or the sider is collapsed) the tab sits on the group title, which turns `green700` |
| Parent of selected (open) | white text weight 600, transparent bg, auto-expanded |
| No permission | **Not rendered at all** — never rendered-then-disabled |
| Collapsed | 72px rail, icons only, submenu opens as a popover |
| Collapse | bottom of the sider: a 36×36 ghost button with `ChevronsLeft` / `ChevronsRight` at 86% white, right-aligned (centered when collapsed), hover `rgba(255,255,255,.14)`, tooltip "Thu gọn menu" / "Mở rộng menu" |

The tab does not animate under `prefers-reduced-motion`.

### 6.2 Header

Height 72, transparent on the page, no border, padding 20 left and 32 right. From left to right:

- **Location**: the path as breadcrumb — group › screen from the menu, the last item in `text1` 600 and the earlier ones `text3`; Trang chủ shows only "Trang chủ", Hồ sơ cá nhân and Đổi mật khẩu show "Tài khoản › …". Beside it the school name (truncated, full name in a tooltip).
- **Quick search pill** "Tìm nhanh màn hình" with a `Ctrl K` key cap; it opens the command palette (§6.3).
- **Notification bell** (`features/com/components/NotificationBell`).
- **Account chip**: 34px avatar (photo or initials), full name over the account type, a chevron; it opens a dropdown **Hồ sơ cá nhân · Đổi mật khẩu · Đăng xuất**.

The header never carries the timetable, clock or date — those live on Trang chủ (§9.4).

### 6.3 Command palette (quick search)

`app/CommandPalette.tsx`, opened with Ctrl/⌘+K anywhere in the shell or by clicking the header quick-search pill (§6.2). A 560-wide modal, 96 from the top, no footer:

- Top: borderless input with a search icon and an `Esc` key cap; placeholder "Tìm màn hình, ví dụ: cán bộ, thời khóa biểu…". Focused and empty on every open.
- List: exactly the screens on the viewer's menu (`visibleMenu`, so hidden screens never leak) plus Hồ sơ cá nhân and Đổi mật khẩu, as text rows "Group / Screen" (group in `text3`). No icons. Matching ignores Vietnamese diacritics and case ("can bo" finds "Cán bộ").
- ↑/↓ move the highlight (`green50`, ↵ at the right); Enter or click opens the screen and closes the palette. No match: one centred line "Không có màn hình nào khớp …".
- It navigates only — it never searches records.

---

## 7. Module identity

Modules are told apart by **words**: the sider label and cluster and the header path (§6.2). There is no per-module accent color; supporting accents (§2.2b) vary the look inside a screen, they do not tag modules.

---

## 8. Components

### 8.0 Page header

Every screen except Trang chủ opens with `shared/components/PageHeader.tsx` (`title`, `extra`), drawn **directly on the page background** — no band, no card — with padding 8×4 and 24 above the next block.

- **Title** — 32/40 700 `text1`, letter-spacing −0.025em (§3).
- **Actions** (`extra`) — the screen's buttons, bottom-aligned on the right, gap 10, wrapping.

No icon tile, no decoration and no explanatory caption under the title; the same goes for hint lines under form fields (a rule is stated once, in its validation message).

### 8.1 Buttons

| Variant | Spec |
| --- | --- |
| Primary | fill `green600`, white text 600, height 38, radius `md`, h-padding 18, shadow `0 6px 16px rgba(10,156,119,.28)` |
| Default | white fill, 1px `borderStrong`, text `text1` |
| Text | no fill/border; header button, quiet actions |
| Danger | fill `danger`, white text — **only** for Hủy tiết, Khóa tài khoản, Xóa |
| Icon-only | 38×38, radius `sm`, `text2` icon, `green50` + `green700` on hover, tooltip mandatory |

**Rules:**
- Exactly **one** primary button per screen. Everything else is Default.
- The dialog-dismiss button is always labelled **"Đóng"**, never "Hủy" (Conventions §4.5 — "Hủy" means cancelling a teaching session).

### 8.2 Lists (card rows)

The screen users spend most time in. Follow exactly. `DataTable` (AntD `Table`) is styled as **rows of separate white cards**.

| Aspect | Spec |
| --- | --- |
| Container | `Card className="table-card"` is transparent (no border, no shadow, body padding 0): rows sit directly on the page background |
| Header | height 40, on the page color (`tableHeaderBg`), 12/600 `text3`, **sentence case**, no rule; sticky on scroll with a `bg` holder so rows scrolling underneath stay hidden |
| Row | one card per row: height 64, white, 1px `border`, radius `lg`, **10px gap** between rows; hover `rowHoverBg` with a `green200` border |
| Selected row | bg `green50`, `green200` border and a 4px `green500` bar on the left edge |
| Cell padding | 14 × 12; first and last column 20 on the outer side |
| Zebra striping | **Not used** |
| Alignment | text left · numbers and scores right · statuses and actions center |
| Action column | sticky right, icon-only, max 3 icons then collapse into "…". Icons are always fully opaque (19px, stroke 2.1) |
| Multi-select | checkbox first column; once rows are selected a **floating action bar** rises from the bottom: `ink` panel, radius `lg`, shadow `modal`, white text with the count in `amber`, translucent white secondary button + primary |
| Pagination | below the last row, on the page background: left "a–b trên tổng N" 13 `text2`, right page buttons; default 20 rows; hidden when everything fits on one page |
| Empty | a dashed `borderStrong` frame (radius `xl`) with one 15/500 `text2` sentence and an optional primary action; no illustration |
| Loading | 5-row skeleton in a white card. **Never** a centered spinner |
| Codes | usernames, abbreviations, cell addresses render as a monospace chip (`.mono`: 12.5px, `green50` fill, `green800` text, radius `xs`) |

Column headers use the short forms from Conventions §4.6: `Lớp · Môn · Giáo viên · Ngày · Tiết · Trạng thái`.


### 8.2b People rows (avatar cell)

Any table or list whose rows are people (staff, students, parents, accounts) leads with a **person cell**:

- 38px round avatar with the initial of the given name on a pale accent (§2.2b): the tone is a hash of the name, so a person has the same color on every screen. Inactive people get `neutralBg` / `text3`. If a photo exists, show the photo.
- Name 14/500 `text1`; below it one 12px `text3` line (person code or email, `tabular-nums`). Inactive people: name in `text3`.
- The code/email moves into this cell — do not keep a separate "Mã hồ sơ" column next to it.
- Implemented once as `shared/components/PersonCell.tsx`. No per-screen avatar code.
- Where the person has a profile page (Hồ sơ học sinh, §9.6), pass `to`: the name becomes a link that keeps the table text colour and only turns `green700` with an underline on hover or focus. The row itself is not clickable, so row selection and the action column keep working.

### 8.3 Filter bar

`shared/components/FilterBar.tsx` is a flat toolbar row directly above a list — no card, 14 below, gap 10, wraps. It re-themes its controls (height 42, radius 22) so every input, select and search box is a **pill**.

- **Quick status filter first**: when a list has a small set of states, show them as an AntD `Segmented` (pill track, white, shadow `card`; the selected segment is a `green500` pill with white text) instead of a select or switch — Cán bộ: "Đang hoạt động | Tất cả hồ sơ"; Tài khoản: "Tất cả | Đang hoạt động | Chờ đổi mật khẩu | Đã khóa".
- Then the search input (320) and the remaining `Select`s (200 each). **Control widths are fixed by `FilterBar` CSS, not by the screen**; do not pass `style={{ width }}` to controls inside a `FilterBar`.
- Do not hide filters in a drawer — nearly every MSMS screen filters by academic year / campus / class.

### 8.4 Forms, modals and drawers

- Range pickers: the default AntD arrow icon loses a stroke at this height, so the separator is a plain `→` glyph in `text3` (global CSS in `index.css`). Do not reintroduce the icon.
- Label **above** the input, not inline-left. Input height 38, radius `md`, 1px `borderStrong`.
- Focus: border `green500` + 3px ring `focusRing`.
- Error: border `danger`, 12px message below the field. The message must state **cause and remedy**, not just failure (Conventions §4.6).
- Modal: radius `lg`, 18/600 `text1` title, width 520 (standard) / 720 (contains a table). Footer right-aligned, Đóng left of Lưu.
- Long forms (about 8 fields or more: Cán bộ, Học sinh, Đơn xin nghỉ, Câu hỏi…) use `FormModal` with `variant="drawer"`: slides in from the right, width 560–640, footer pinned to the bottom with Đóng · Lưu right-aligned. Same validation, error and close rules as the modal. Short forms (Phân hiệu, Lớp, Năm học, Môn học, Ngày nghỉ, Khung giờ tiết, Bài đăng…) stay a centred modal.
- **Irreversible actions** (cancel session, publish timetable, lock account) require a confirm modal containing a **numeric impact summary**, e.g. `"Sẽ hủy 23 tiết của 6 lớp."`

### 8.5 Status

A tag (height 26, padding 0 10 0 8, radius 8) with the group's solid mid-tone background, a 14px white icon (active `CircleCheck`, pending `Clock`, neutral `CircleMinus`, danger `CircleAlert`, info `Info`), then the label 12/600 in white (§2.4). No border. Rendered by one shared `<StatusBadge domain value />` that calls `statusGroup()` and `labels.ts`.

### 8.6 Stat tiles

`shared/components/StatCard.tsx` (props: `label`, `value`, `hint`, `variant`, `attention`, `icon`, `tone`, `meter`, `onClick`, `className`, `children`); never hand-build a KPI tile. Catalog screens (Phân hiệu, Lớp, Môn học, Học sinh…) put their tiles in `shared/components/StatStrip.tsx`:

- **Strip.** Four tiles in one row, gap 14, 16 above the list. Each tile is a flat pastel card (radius 22, no border, no shadow, padding 18×22) and the four take one tone each, in order: `green50`, `skyBg`, `violetBg`, `amberBg` (`--cell` is the matching `*Fg`). No icons.
- **Tile.** Label 14/600 `text2`; value 38/46 700 `ink`, `tabular-nums`, `vi-VN` thousands separator; foot (min height 20, 13 `text2`) holds `hint` — context derived from the data (an average, a date), never a repeat of the label. `meter` (0–100) adds a 7px bar in the tile's tone under the value, only when there is a real ratio.
- `attention` (a "needs attention" metric above zero): amber dot before the label, value in `amberInk`. Never as decoration.
- Clickable when a source list screen exists: hover lifts 2px, "Xem →" 13/600 `green700` at the right of the foot. Not clickable when the target is not built or the viewer cannot open it.
- Below 1100px the strip folds to two columns.

Outside a strip a tile is a bento tile (white, radius `xl`, 1px `border`, shadow `card`, padding 22×24) that may carry the `icon` chip (40×40, tone fill) and `variant="accent"` (the tinted tile, `gradient.accent`, value 56/64 `green700`, at most one per screen). The Bảng điều khiển screens use their own `Tile` (§9.4).

### 8.7 System feedback

| Channel | When |
| --- | --- |
| Toast, top-right | Saved, deleted — auto-dismiss 3s |
| In-page alert | Must-read warnings: teacher conflicts, sessions about to be deleted |
| Modal | Irreversible actions only |

In-page alerts are always rendered with `shared/components/InlineAlert.tsx` (icon on, 16px space below built in) — never AntD `Alert` with a hand-set `marginBottom`.

Never use a toast for an error the user must fix — that error has to stay on screen.

---

## 9. Screens that need explicit specs

### 9.1 Timetable grid (SCD-01)

Sticky header row **and** sticky first columns, inside a white card (1px `border`, radius `xl`, shadow `card`). Rows = Thứ × Buổi × Tiết, columns = classes.

- Header row: `sunken` background, class names 12/600 `text2`.
- Day column: the weekday 700 `green700` on `green50`; a 2px `borderStrong` rule starts each day.
- Filled cell: a **rounded chip** (radius `md`) inside a 5px cell padding, colored **by subject** — the subject abbreviation hashes to one of the six accents (§2.2b), so a subject keeps its color across classes and versions. Bg = accent `*Bg` plus a 3px inset left bar in accent `*Fg`; two lines — subject 13/700 `text1`, teacher 11 `text2`. Text never takes the accent color.
- Empty cell: white, `hoverBg` on hover.
- Morning/Afternoon separated by an 8px band row in `sunken`.
- Daily schedule (Lịch dạy): a cancelled period is a `neutralBg` chip with struck-through text; a pending period is an `amberBg` chip with a 1.5px `amber` outline. Filled periods keep their subject color.
- My teaching schedule (Lịch dạy của tôi, teacher): the same grid turned into a week — rows = Buổi × Tiết, columns = Thứ 2 → Thứ 7 of the chosen week, each header showing the weekday and `DD/MM`; today's header is `green700` on `green50`. A chip reads subject 13/700 and `class · status` 11 `text2` (status only for Chờ xử lý / Đã hủy); a cancelled period and its replacement stack in the same cell, the live one first. Week picker with previous/next arrows and a "Tuần này" button.
- Department head view (Lịch dạy, teacher holding the department head responsibility): the page title becomes **Lịch dạy** and a segmented switch **Của tôi / Giáo viên trong tổ** opens the filter row. *Của tôi* is My teaching schedule above. *Giáo viên trong tổ* adds a searchable select of the department's teachers (the head excluded) before the week picker and shows that teacher's week in the same grid, read-only, lessons of every campus; the second chip line stays `class · status`. Until a teacher is picked, an info alert asks to pick one and no grid is shown. Teachers who are not department heads never see the switch.
- Lịch dạy view modes (Principal, Vice Principal): a segmented switch **Theo ngày / Theo lớp / Theo giáo viên** beside the campus select. *Theo ngày* is the daily grid above. *Theo lớp* and *Theo giáo viên* pick one class or one teacher (searchable select) and show the same week grid as My teaching schedule; the second chip line is the teacher name in the class view, and `class · campus` in the teacher view. The three tabs are read-only. The Vice Principal also gets an **Điều chỉnh** button at the far right of the filter row, apart from the tabs: it turns the week grid into the adjustment mode (class select, click a lesson to change teacher or cancel, click an empty cell to add a make-up lesson), the button becomes a filled **Xong** and pressing it, or picking a view tab, leaves the mode. The Principal never sees the button. Menu Thời khóa biểu › Thời khóa biểu and Tải giảng dạy are also open to the Principal, read-only: no template, upload, draft edit or publish actions.
- Conflicting cell: 2px `danger` border + red dot top-right.

#### Draft editing (Vice Principal, before Publish)

The draft version opens in the same grid, now editable. Editing applies only while the version is Nháp; a published version is read-only.

- **Drag.** A filled chip is draggable (`@dnd-kit/core`). While dragging, the chip follows the pointer at 90% opacity with shadow `pop`; the source cell shows a dashed `borderStrong` outline. A cell in another class column does not accept the drop (no highlight, cursor `not-allowed`). Dropping on an empty cell moves the lesson; dropping on a filled cell swaps the two. A drop that creates a conflict is still kept and the conflicting cells take the conflicting-cell style above — no blocking dialog.
- **Edited marker.** A cell that differs from the imported file carries a 6px `amber` dot top-left. A "Khôi phục về file đã nhập" button in the page header (`Button` secondary, confirm dialog) reverts the whole draft.
- **Off-specialization marker.** When the teacher has declared teaching subjects that do not include the cell's subject, the teacher line of the chip gets a wavy `amber` underline and the tooltip adds "(trái chuyên môn)". The side panel shows a one-line `warning` alert "N tiết giáo viên dạy trái chuyên môn" under the conflicts; it never blocks Publish.
- **Cell click.** An empty cell opens the standard form dialog (§8.4) "Thêm tiết" with two searchable selects, **Môn** and **Giáo viên**. A filled cell opens the same dialog with **Giáo viên** (searchable select) and a `danger` text button "Xóa tiết khỏi bản Nháp" that asks for confirmation. The **Giáo viên** list holds the subject's department plus teachers of that subject from other departments, matching teachers first; each row ends with a green `Tag` "Đúng chuyên môn" or an orange `Tag` "Trái chuyên môn" (no tag when the teacher declared none). The same ordering and tags apply to every teacher select tied to a subject: substitute suggestions, Đổi giáo viên and Thêm tiết bù. Every change saves immediately; the draft has no Save button.
- **Conflict list.** A side panel beside the grid lists the remaining conflicts, one row per conflict with the occupying lesson's campus and its Vice Principal (Business Spec BR-14). Clicking a row scrolls the grid to the cell. Publish is disabled while the list is not empty.
- **Publish confirmation.** "Phát hành" opens a dialog, not a separate screen: a start-date picker (defaults to today, selectable up to the end of the semester, past days disabled; changing it recomputes the preview, and a red notice blocks publishing when today already has lessons for these classes), lessons to delete and create grouped by class and date, an amber warning with the count of Chỉnh tay, make-up and pending lessons that will be deleted, an amber notice listing classes that still have no lessons, and a confirm button.

### 9.2 Import error table (BR-11, BR-12)

Top panel in `danger` tint: `"Từ chối 1 file · 7 lỗi"`. Error table has 4 columns: **Ô/Dòng · Cột · Giá trị gốc · Nguyên nhân**. Cell addresses render in monospace (`D12`). Clicking an error row scrolls the file preview to that cell.

The "Đã có, bỏ qua" section is a separate collapsed table below, neutral grey — it is not an error.

### 9.3 Attendance (ATT-01)

Students render as **row cards**, not a table: avatar + name on the left, three segmented buttons **Có mặt / Muộn / Vắng** on the right, colored per §2.4.

Top bar shows live counts per status. When School Admin is backfilling, show an amber banner: `"Nhập bù cho tiết ngày 12/10 — ghi nhận người sửa."`

### 9.4 Trang chủ and Bảng điều khiển

Two different things; do not merge them (Business Spec §5.1).

#### Trang chủ

Every account type. Everything is in `features/adm/pages/HomePage.tsx` and `home.css` (prefix `hm-`). It never carries KPI tiles, charts, shortcuts or a news feed.

- **Sky panel (greeting).** A wide panel whose gradient follows the clock — dawn, day, dusk, night — with two soft clouds. Left: the school crest (84px) and the greeting in two lines, "Chào buổi sáng," / the given name (sáng before 12h, chiều before 18h, else tối). Every account also gets a 12-hour **analog dial** on the right: the day's period slots are drawn as arcs on the face at their real clock positions (a period not yet reached is faint, the current one solid), the digital time under the hands, and one sentence saying which period is running. Student and Parent get the panel without the dial.
- **Three white cards** in a grid, for every account type.
  - **Hôm nay** — head: today's weekday and `DD/MM`. Body: a **vertical timeline** of every active period slot: start time over end time on the left, a node on a 2px `border` rail, then "Tiết n" and, for teachers, the class (700) · subject of their own lesson. Sáng / Chiều captions open each session. Rows not started are faint, past rows fainter; **only the current row is full `ink` with a filled `amber` node, a soft halo pulse and an "Đang diễn ra" pill.** Sunday or a school-wide holiday replaces it with "Hôm nay trường nghỉ" + reason; no slots configured shows "Trường chưa khai khung giờ tiết."
  - **Năm học** (year name aside on the title row) — the semester name 22/600 `ink` with "Tuần **n** / N" at the right (counts up); under it **one block per week** of the semester: past weeks `green600`, the current week `amber`, taller with a halo, future weeks `neutralBg`; they grow up with a 30ms stagger. Start and end dates under it. Outside a semester: "Sắp tới: …" with all weeks grey. No year: "Chưa có năm học nào."
  - **Ngày nghỉ sắp tới** — left the **countdown**: days left 80/84 600 `ink` (counts up; "Nay" on the day itself) with "ngày nữa là {reason}"; right a **month calendar** (Monday-first, T2…CN) of that holiday's month headed "Tháng n" and, for a campus holiday, the campus name: the holiday a solid `amber` disc with a halo, other holidays `amber` 30% discs, today a 2px `ink` ring. Up to two more holidays follow as hairline rows (date, reason, "n ngày"). Empty: "Không còn ngày nghỉ nào trong năm học."
- Cards fade and rise in one after another; all motion is off under `prefers-reduced-motion`.

#### Bảng điều khiển

The sider group **Bảng điều khiển** (cluster Tổng quan) holds one screen per role, all in `features/adm` and routed under `/dashboard/*`: **Tình hình toàn trường** (Principal) · **Tình hình phân hiệu** (Vice Principal) · **Tình hình tổ chuyên môn** (tổ trưởng) · **Tình hình lớp chủ nhiệm** (chủ nhiệm) · **Thống kê hệ thống** (School Admin). Each Tình hình screen covers operations, grading and practice assignments. `/dashboard` itself redirects to the first screen the viewer may open. These are not lists (§8.2): the four Tình hình screens are overview dashboards sharing one layout, so they read as one set of reports; only the numbers and charts change with the role. Kit: `components/BoardKit.tsx` and `board.css` (prefix `bd-`), the tiles and blocks shared by the four screens (rate and count tiles, trend, attendance mix) in `components/leadership.tsx`, number and week helpers in `components/dashboardFormat.ts`. The principal and vice-principal pages both render `components/LeadershipBoard.tsx` (scope `school` or `campus`); the Học tập blocks of all four screens, the year-end strip, the vice-principal chips and the homeroom summer strip live in `components/study.tsx` and `study.css` (prefix `ld-`).

- **Shell.** A column (`.bd`, gap 16): a header with only the title 26/34 700 and no subtitle line. The title names the scope when there is only one: "Tình hình toàn trường", "Tình hình Phân hiệu 1" (a Vice Principal leading one campus), "Tình hình tổ Toán - Tin", "Tình hình lớp 6A". The time window is not repeated in the header because every block already says it ("4 tuần", "Tuần 9 … Tuần 12"). At the right sit the scope tools, always as `Select`s so any number of campuses fits: campus ("Cả trường" plus each campus for the Principal, "Mọi phân hiệu phụ trách" plus each led campus for a Vice Principal leading several; shown only when there is more than one) and grade where it applies. No `PageHeader` here.
- **One layout for every role** (`board.css`): a row of four pastel `Tile`s (`bd-tiles`, two per row below 1100px), then two groups headed by a small uppercase `Section` label with a hairline — **Chuyên cần** (or **Giảng dạy** for the department) and **Học tập**. Each group is `bd-row--21` (8-week chart 2/3 beside a side block 1/3), the attendance group adds a `bd-row--auto` row of small blocks. No lists of classes, departments or teachers and no comparison table: detailed comparison is left to MSMS AI.
- **Panels.** `Panel` / `bd-panel`: white, radius 18, 1px `border`, shadow `card`, padding 16×18, title 15/700 with a muted meta on the right ("8 tuần", "4 tuần"). Thống kê hệ thống keeps its one tinted panel (`bd-panel--tint`).
- **Tile**: colours borrowed from Thống kê hệ thống (mint, sky, sun, lilac, peach, aqua) without its ring decoration; a soft white glow in the top-right corner instead. Label 13/600, number 30/700 with a small unit, an 84×30 mini line in the tile's own darker hue when at least three weeks have data, and a foot line only when it says something (the change against the previous 4 weeks, or context such as "tiết đã qua trong 4 tuần"). A pending task tied to the number sits at the bottom of the tile as a white pill with a coral dot ("3 học sinh vắng liền ›") that opens the screen where it is fixed.
- **Charts are drawn in code** (SVG and CSS, no charting library), all in `BoardKit`: `LineChart` with **one** line in brand green for the scope being viewed (the homeroom screen adds the grade average as a grey dashed line), a coral dashed threshold line, crosshair and tooltip on hover; `MeterList` (one bar per campus, grade or subject in a single colour, coral under the threshold, dashed threshold mark) for every comparison between groups, so new campuses, grades or subjects never need new colours; `SegmentBar` (attendance mix: total, segmented bar, legend with counts and shares); `WeekStack` (affected sessions per week, three fixed statuses: substituted green, cancelled amber, pending coral, absent-teacher count on top); `HBars` (teaching load with a dashed average mark); and the bar `Trend` used by Thống kê hệ thống. Status colours (good `green`, warn `amber`, low `coral`) mark state only and always come with words. Thresholds: attendance below 90%, submission below 50%.
- **Missing data.** No mini line under three weeks, no delta without a previous period, no campus or grade without students, the campus block only when viewing more than one campus.
- **Tình hình toàn trường / Tình hình phân hiệu** (one screen, `LeadershipBoard`): tiles Chuyên cần (foot: delta, then "vắng không phép x%"; pill học sinh vắng liền) · Tiết bị ảnh hưởng (pill tiết chưa có người dạy; opens Giáo viên vắng for the principal, the Điều chỉnh grid of Lịch dạy for a vice principal) · Nhập điểm (sun; % of cells filled, foot "hạn DD/MM · còn N ngày" or "… đã hết hạn nhập"; pill "N sổ chưa đủ điểm" from 14 days before the deadline; opens Sổ điểm) · Bài tập về nhà (pill "N bài nộp dưới 50%").
  - **Year-end strip** (`ld-stage`, mint band under the header, only between the end of a year and its last rollover): "Năm học 2025-2026" then three pills joined by short rules — Duyệt kết quả năm → Xét hè → Kết chuyển x/y lớp. Done steps turn to green text with a tick, the current one is an amber pill and a button with › opening Duyệt kết quả năm or Kết chuyển.
  - **Chuyên cần**: 8-week line beside the attendance mix (five parts, the grey one being Chưa điểm danh, total in "lượt cần điểm danh"); below it one full-width panel "Chuyên cần theo phân hiệu / theo khối" with a `Seg` Phân hiệu | Khối in the meta when more than one campus is in view, meters in two columns.
  - **Học tập**: a vice principal first sees two white chips (`ld-chips`): "N em chờ xếp lớp" (small "M em ở lại lớp") opening Xếp lớp, and "N tiết chờ bạn xử lý" opening Lịch dạy; the number turns amber when not zero. During the semester: **Sổ điểm nhập chậm** (2/3; the six least-filled books as rows class · subject, teacher below, a meter and %; meta "x/y sổ chưa đủ"; a calm tick line when all are full) beside **Cần chú ý** (1/3, top-aligned; a big number "em có môn điểm trung bình đang dưới 5,0" and grey chips per grade). After the entry deadline both are replaced by **Học lực** and **Rèn luyện** of the semester side by side: one stacked bar per grade (Tốt green, Khá soft, Đạt amber, Chưa đạt coral, Chưa đủ dữ liệu grey) with the head count and a shared legend.
- **Tình hình tổ chuyên môn**: tiles Tiết bị ảnh hưởng (thầy cô vắng hôm nay) · Tiết chưa điểm danh (peach) · Nhập điểm của tổ (sun; pill "N sổ chưa đủ điểm" from 14 days before the deadline) · Bài tập về nhà (pill thầy cô chưa giao bài). Giảng dạy: affected sessions by week beside the teaching load. Học tập: **Nhập điểm theo giáo viên** (2/3; the six slowest teachers as rows name, "x/y sổ chưa đủ", meter and %, then a quiet "và N thầy cô khác") beside **Dưới 5,0 theo lớp** (1/3; a `Seg` of the department's subjects in the meta, one coral meter per class with %, "Chưa đạt theo lớp" for a comment subject). After the deadline the left panel becomes **Điểm trung bình môn**: one stacked bar per scored subject with the legend Từ 8,0 · 6,5 – dưới 8 · 5,0 – dưới 6,5 · Dưới 5,0 · Chưa đủ điểm.
- **Tình hình lớp chủ nhiệm**: a class `Seg` when the teacher has more than one. An amber summer strip (`ld-summer`) under the header while the last year's summer review is open: "Hè 2025-2026 · N em kiểm tra lại · M em rèn luyện hè · K em rèn luyện hè chưa đánh giá ›" opening Duyệt kết quả năm. Tiles Sĩ số hôm nay (pill đơn nghỉ chờ duyệt, opens Đơn xin nghỉ) · Chuyên cần with the grade average (học sinh vắng liền, opens Danh sách học sinh) · Điểm lớp (sun; pill "N môn chưa đủ điểm" from 14 days before the deadline) · Bài tập về nhà. Chuyên cần: the class line with the grade average beside the mix. Học tập: **Môn chưa đủ điểm** (2/3; subject, teacher, meter, %; a dashed footer "Rèn luyện: N em chưa xếp ›" opening Rèn luyện) beside **Em cần chú ý** (1/3; one row per pupil, name then small pink chips "Toán 4,0", "Giáo dục thể chất Chưa đạt"). After the deadline the left panel becomes **Kết quả học kỳ**: two stacked bars, Học lực and Rèn luyện. No MSMS AI on the department and homeroom screens.
- **MSMS AI (Principal and Vice Principal only)** (`components/AiAssistant.tsx`, `ai-assistant.css`, prefix `aia-`): the avatar of §9.5 floats bottom-right at 84px (the page keeps 140px free at the bottom, the avatar's full height, so at the end of the page it sits on the background and never covers the last block). A one-line speech bubble with the fixed line "Cần báo cáo, phân tích hãy hỏi mình nhé!" sits to the left of the avatar, tail pointing at it, while the avatar looks happy: on the first visit of a session for about 6 seconds, and again whenever the page is scrolled to its end, filling the empty strip beside the avatar; scrolling back up folds it so it never covers figures. Clicking the avatar or the bubble turns the content area into the chat screen: the sider and header stay, the board is hidden but kept mounted (filters and data are not lost), and "Quay lại bảng" or Esc brings the board back at the scroll position it was left. The chat screen is one card filling the content area; only the conversation scrolls, in a centred column at most 1180px wide; an answer fills the whole column (22px 26px padding, 15px text) so figure cards, ranking tables and charts have room, and the text box and Send button are 54px high. Before the first question the column shows the avatar, a greeting and four fixed, basic suggested questions (`components/aiPrompts.ts`), one per area: "Chuyên cần toàn trường tuần này thế nào?" ("phân hiệu" on the Vice Principal screen), "Điểm trung bình môn Toán các khối học kỳ này?", "Em nào đang cần chú ý?", "Giáo viên nào vắng nhiều nhất tháng này?"; only what the figures can answer, never "why". No caption under the text box. The text box sits at the bottom (Enter sends, Shift+Enter breaks the line). Typing `@` opens a small panel above the box: a hint until two letters are typed, then the students and teachers in scope that match (accent-insensitive; arrow keys and Enter or Tab pick, Esc closes the panel only), or a line saying nobody matches; the chosen name stays in the text and is sent as its code (BR-29). Each chosen `@name` shows as a sky-blue tag both in the text box while typing and in the sent bubble; the box is a transparent textarea over a layer that redraws the same text with the tags, so an `@name` edited by hand loses its colour exactly when it would no longer be sent as a code. While waiting, the header avatar thinks, the subtitle says "Đang xem số liệu…" and a bubble shows three dots. The system prompt fixes the shape of an answer and `components/AiAnswer.tsx` gives each part its own look: the first line "Phạm vi: Toàn trường · 4 tuần qua (27/10–23/11/2026)" is written by the backend from the scope and period of the queries that really ran (never by the AI) and becomes small grey pills; an answer that asks a question back has no such line; the conclusion sentence after it is larger and semibold (19px); a bullet list whose every line is "Tên: **số** ghi chú" becomes a row of mint figure cards (14px label, 34px ink number, note under it; at least 220px wide); a numbered list (ranking, comparison) becomes rows with a round rank badge and hairline dividers; a closing paragraph starting "Gợi ý:" or "Lưu ý:" sits in a sunken box. Anything off that shape still renders as plain paragraphs, `- ` bullets, small tables and **bold**. Each chart the backend built sits under the text in a hairline card: a weekly percentage trend uses the one-line `LineChart`, everything else uses one-colour `HBars` with the threshold as a thin mark and bars on the wrong side of it in coral. Nothing is printed under the answer after the text and charts. Errors (AI down, quota, rate limit) come back as a warn-tone bubble and the header avatar shakes; they are not sent back as history. The conversation lives only in the open tab: each question sends the last 20 exchanges, the assistant's side as the code-bearing `historyText` the server returned.
- **Thống kê hệ thống**: the tinted panel with accounts (total, active, pending password change, locked, never signed in — each opens Tài khoản) and the 7-day activity trend; "Quy mô trường" as four hue chips; **"Dữ liệu cần bổ sung"** — staff, studying pupils and their parents without an account, teachers without a department; only items above zero, each a row that opens the screen where it is fixed; accounts by type; timetable publication per campus this semester.
- Empty states are one short sentence in `text2` (or `green800` when it is good news); loading is a skeleton, never a centred spinner.

### 9.5 Bài tập về nhà (LRN)

Mô-đun này là ngoại lệ có chủ ý của §8: không dùng khung danh sách – bộ lọc – bảng của các màn quản trị. Mỗi màn có bố cục riêng theo việc người dùng đang làm, nhưng vẫn dùng chung token màu, bo góc, đổ bóng và font của hệ thống. Nhóm menu là **Bài tập về nhà**; mục con theo vai trò: giáo viên **Kho câu hỏi · Soạn đề · Bài tập đã giao** (tổ trưởng theo dõi việc giao bài của tổ ở **Bảng điều khiển › Tình hình tổ chuyên môn**), học sinh **Bài tập được giao · Danh sách bài tập**, phụ huynh **Bài tập của con**. Toàn bộ nằm trong `features/lrn`, kiểu riêng ở `components/lrn.css` và `components/msms-ai.css`.

- **Nguyên tắc.** Không icon trang trí: chữ cái đầu của môn (`SubjectMark`) và con số lớn thay cho icon. Bộ lọc chỉ có khi thật cần (môn khi có từ hai môn; bức tường điểm; kho câu hỏi gồm tìm kiếm, môn, khối). Màu theo môn dùng cùng công thức góc vàng với lưới thời khóa biểu (`subjectVars`, ba sắc `--sj-bg`, `--sj-mid`, `--sj-fg`). Bo góc lớn (20–32px), con số điểm to, màu điểm theo mức: ≥ 8 xanh lá, ≥ 6,5 xanh dương, ≥ 5 hổ phách, dưới 5 san hô.
- **MSMS AI (`MsmsAi`, `AiAvatar`, `AiBubble`, `TypedText`).** Avatar là `logo/chatbot.png` kèm bong bóng chat. Bốn trạng thái: `idle` (lơ lửng), `thinking` (lắc đầu, ba chấm), `happy` (nhún nhảy), `warn` (rung). Chuyển động chỉ bằng CSS, tắt khi người dùng chọn giảm chuyển động. Lời nói được gõ dần từng ký tự. Lời nhắn soạn sẵn ở `aiLines.ts`, chọn ngẫu nhiên theo nhóm, không lưu và không gọi AI. MSMS AI xuất hiện ở bốn nơi: quầy soạn câu hỏi, đồng hồ khi làm bài, khung phân tích và các trạng thái rỗng.
- **Kho câu hỏi.** Hai cột: bên trái là **quầy soạn của MSMS AI** (môn, khối 6–9 dạng nút tròn, bài học chọn từ mục lục sách, nhóm theo chương, mỗi bài là tên bài kèm viên thuốc số trang ở bên phải, ô gợi ý thêm không bắt buộc, bộ sách cố định "Kết nối tri thức với cuộc sống", số câu theo từng độ khó (bốn hàng, mỗi hàng nhãn độ khó và nút cộng trừ, tổng tối đa 10), nút lớn "Nhờ MSMS AI soạn"; lúc đang soạn avatar lắc đầu và các bước đổi dần như "Đang mở sách giáo khoa…"), bên phải là danh sách với ba tab gạch chân **Kho chung · Của tôi · Nháp** và dòng tìm kiếm gọn, thêm ô lọc độ khó (có "Chưa phân loại"). Mỗi câu là một dòng có vạch màu theo môn, kèm nhãn độ khó là bốn vạch tăng dần như cột sóng, số vạch tô đậm là mức (Nhận biết một vạch, Vận dụng cao bốn vạch); câu của mình chưa có độ khó hiện ô chọn nhanh để phân loại; bấm vào để mở đáp án và giải thích, với câu AI soạn thì thêm dòng nguồn gồm tên bài, viên thuốc số trang ("trang 27" hoặc "trang 9–12") và tên sách, kèm nút "Xem trang sách" mở ảnh các trang của bài; nút Duyệt, Sửa, Ẩn, Xóa nháp hiện khi rê chuột. Tab Nháp có thanh duyệt nhiều câu: ô Chọn tất cả, và nút Duyệt các câu đã chọn đặt lệch phải (mỗi nháp có ô chọn ở đầu dòng). Nháp có viền nét đứt tím. "Xem thêm" thay cho phân trang. Soạn tay mở ngăn kéo với bốn nút chọn độ khó (mỗi nút một dòng gợi ý ngắn) và bốn lựa chọn, bấm chữ cái để đánh dấu đáp án đúng.
- **Soạn đề** (đường dẫn `/lrn/assign`) là một trang rộng, không chia đôi, chia **bốn bước** theo chiều ngang có thanh bước ở đầu trang: **Thông tin** (môn chọn bằng nút lớn kèm chữ cái đầu, khối, tên đề, lời dặn, thời gian làm), **Chọn câu**, **Điểm và xem đề**, **Hoàn tất**. Thanh dưới cùng dính theo cuộn có Quay lại, tóm tắt (số câu theo độ khó, tổng điểm) và nút Tiếp tục kèm dòng "Còn thiếu: …". Bước Chọn câu có hai tab **Theo ma trận đề** (bảng chủ đề × bốn độ khó, mỗi ô là số câu cần lấy kèm số câu kho đang có, hàng cuối là cơ cấu đề, nút chọn ngẫu nhiên và dòng báo ô thiếu câu) và **Chọn tay** (bấm vào dòng, lọc theo khối, độ khó, chủ đề; câu chưa phân loại bị khóa). Bước Điểm và xem đề: bốn thẻ điểm theo phần (mỗi độ khó một thẻ gồm số câu, ô tổng điểm và điểm mỗi câu tự tính, hai nút Gợi ý theo độ khó và Chia đều, dòng tổng xanh khi đủ 10 điểm và đỏ khi thiếu hoặc dư), bên dưới là bản xem lại cả đề đúng như học sinh thấy, có đánh dấu đáp án đúng, nút lên xuống và bỏ câu. Bước Hoàn tất có hai khung cạnh nhau: **Giao cho lớp** (chọn một hay nhiều lớp của môn, giờ mở, hạn nộp có mốc gợi ý "Tối nay 21:00", "Ngày mai 21:00"…, hộp xác nhận nêu rõ bài không sửa được sau khi giao; mỗi lớp là một bài giao riêng) và **Tạo bản in đề** (hộp tick Kèm đáp án, nút Tải Word và Tải PDF, không hỏi lớp hay hạn nộp). Lớp và hạn nộp chỉ hỏi ở bước này vì chỉ việc giao mới dùng đến.
- **Bài tập được giao (học sinh).** Dải đầu có lời của MSMS AI nói thẳng bài nào sắp hết hạn. Bên dưới là **dòng thời gian** theo ngày hết hạn (Hôm nay, Ngày mai, Thứ…); mỗi bài là một thẻ rộng có vạch màu theo môn, chữ cái môn, số câu, thời lượng, nhãn "Còn 4 giờ" và lối "Làm bài" hoặc "Làm tiếp". Bài chưa tới giờ mở thì mờ và ghi giờ mở.
- **Làm bài** (`AttemptPage`) là chế độ **toàn màn hình**, phủ lên cả khung ứng dụng, mỗi lần một câu: thanh trên có Thoát (bài giữ lại), tên bài, thanh tiến độ, trạng thái tự lưu và nút **Nộp bài**; giữa màn hình là thẻ câu hỏi lớn, các lựa chọn dạng nút to (chọn một dùng ô tròn, chọn nhiều dùng ô vuông), phím A–D hoặc 1–4 để chọn và mũi tên để đổi câu; dưới thẻ là dải số câu. Bài có thời lượng có màn **Bắt đầu** trước. Góc phải dưới là **MSMS AI**: bong bóng chứa đồng hồ đếm ngược (đổi sang đỏ và nảy ở phút cuối, không báo sớm hơn) và các lời nhắn; bấm vào avatar để thu nhỏ. Bấm Nộp bài mở hộp **xem lại** với lưới số câu (ô nét đứt là câu chưa làm). Hết giờ thì tự nộp.
- **Kết quả** (`ResultView`): thẻ đầu có vòng điểm lớn, tên bài, số câu đúng và lời của MSMS AI theo mức điểm; dải số câu tròn xanh/đỏ dính ở đầu, bấm để nhảy tới câu và có nút "Chỉ câu sai"; mỗi câu là một thẻ có vạch xanh hoặc đỏ, đáp án đúng, lựa chọn của học sinh và giải thích; **khung phân tích AI ở cuối trang** gồm nhận xét chung, điểm mạnh, cần cải thiện, các câu sai kèm lý do (bấm để nhảy tới câu) và những gì nên ôn. Đang phân tích thì avatar lắc đầu và trang tự hỏi lại vài giây một lần; phân tích lỗi thì khung biến mất, không có nút thử lại. Học sinh, phụ huynh và giáo viên cùng dùng giao diện này.
- **Danh sách bài tập (học sinh) và Bài tập của con (phụ huynh)** là **bức tường điểm**: số điểm trung bình thật lớn, mỗi bài là một ô pastel theo màu môn với con số điểm khổng lồ, tên bài và dải ô nhỏ cho từng câu (xanh đúng, san hô sai). Bài không nộp là ô viền nét đứt. Phụ huynh có nhiều con chọn con ở dải thẻ tròn phía trên.
- **Bài tập đã giao (giáo viên)** chia hai cột: bên trái là danh sách nhóm **Đang mở** và **Đã đóng**, mỗi bài có vòng tròn nhỏ cho số bài đã nộp; bên phải là chi tiết bài đang chọn (mã bài nằm trên đường dẫn `?id=`): ba ô số (đã nộp, điểm trung bình, trạng thái), hai tab **Học sinh** và **Đề bài**. Danh sách học sinh có thanh điểm màu theo mức, sắp theo tên hoặc điểm thấp trước; bấm một em đã nộp mở ngăn kéo kết quả đầy đủ kèm phân tích AI. Dưới phần đầu của bài luôn có hộp tick Kèm đáp án và hai nút **Tải PDF**, **Tải Word**: bấm thì tải về file của đề để tự in hoặc chỉnh sửa. Tab **Đề bài** hiện mỗi câu với độ khó và điểm, cùng dải tóm tắt số câu và điểm theo phần.

### 9.6 Hồ sơ học sinh (PPL-02)

Read-only page of one student at `/ppl/students/:id` (Office Staff, Principal, Vice Principal, opened from the name in Hồ sơ › Học sinh) and `/sch/homeroom-students/:id` (homeroom teacher, opened from the name in Danh sách học sinh). Both paths render the same `features/ppl/pages/StudentProfilePage.tsx`, so the menu entry the user came from decides access and the breadcrumb. Styles live in `features/ppl/components/student-profile.css`.

- **Page header**: title "Hồ sơ học sinh", **Quay lại** (back to the list the user came from, or to that role's list when opened by URL) and, for the homeroom teacher only, a primary **Báo cáo tuần** button that opens the weekly report with the student preselected (`/par/weekly-reports?studentId=`). No edit actions: editing stays in the directory.
- **Hero band**: mint-to-white gradient like the homeroom roster hero (neutral grey for a student who has left). 76px avatar, the name at 28/800 `ink`, the status badge beside it, then code · age · gender. The current class sits on the right, split off by a mint hairline: a small label, the class name at 34/800 `green700` and the campus below; with no current class it says "Chưa xếp lớp" or "Rời trường {ngày}".
- **Ghi chú**: when the profile has a note, an amber band (`amberSoft`, 4px `amber` left edge, uppercase `amberInk` label) right under the hero, before anything else.
- **Two columns** (narrow left 280–360px, wide right): left holds **Thông tin cá nhân** (label/value rows with dashed separators; empty values show a muted dash) and **Phụ huynh** (avatar, name, relationship, phone at 18/700 `green700` as a `tel:` link, email). Right holds **Lịch sử lớp**.
- **Lịch sử lớp**: a vertical timeline, newest first; school year on the left, class name 16/700 and campus, then the date range and the reason an enrollment ended. The current class has a filled `green500` dot with a `green100` halo and an "Đang học" tag.
- No homework results on this page (permission matrix).

### 9.7 Hồ sơ cán bộ (PPL-01)

Read-only page of one staff member at `/ppl/staff/:id`, opened from the name in Hồ sơ › Cán bộ (School Admin, Principal, Vice Principal). Same frame and styles as Hồ sơ học sinh (§9.6, `features/ppl/pages/StaffProfilePage.tsx`, shared `student-profile.css`); no edit actions, editing and deactivation stay in the directory.

- **Hero band**: avatar, name, profile status badge, code · position · teacher abbreviation. On the right the primary campus and the department.
- **Left**: Thông tin cá nhân (date of birth, gender, national ID, phone, email, address, hire date, account type).
- **Right, first card**: **Bằng cấp & chuyên môn** — the degree in large green text, under it "place · Tốt nghiệp year"; on the right one green pill per teaching subject. Nothing declared → one muted line "Chưa khai bằng cấp, chuyên môn." instead of empty rows. The directory list shows only Bằng cấp with Chuyên môn giảng dạy as the second line of the same cell.
- **Right, below**: **Trách nhiệm** as a vertical timeline, current ones first with the filled green dot (Phụ trách phân hiệu / Tổ trưởng / Chủ nhiệm lớp, with the date range), then ended ones. **Giảng dạy học kỳ này** lists class, subject, campus and periods per week from the latest published timetable; the Vice Principal sees only the campuses in charge.

### 9.8 Xếp lớp (SCH-05)

`/sch/class-placement`. The Vice Principal sees two tabs split by when the work happens; Principal and Office Staff see only the class list, read-only.

- **Chia lớp đầu năm** (default tab, orange badge = pupils waiting): a `Segmented` grade picker (Khối 6–9, each with its waiting count) and a one-line summary "N em chờ xếp lớp · Nam / Nữ · Điểm TB". Below, one white bar holds two visually distinct groups — **Lớp nhận**: one pill per class, toggled on (green, check mark) or off (grey); **Tiêu chí**: **Chia đều học lực** and **Cân bằng nam nữ**, each in its own rounded box with the label first and a small switch after it (box tinted green while on) — separated by a thin divider, and the **Chia tự động** button on the right. Built for hundreds to thousands of pupils, so no drag and drop and no column per class:
  - **Summary cards**, one per class plus a warm-tinted **Chưa xếp** card: big number = class size after placing (with "+N" new), under it "nam · nữ · TB điểm". Cards update live and act as filters (click again or "Bỏ lọc" to clear).
  - **Pupil table** of the waiting list only (pupils already in a class are seen in Danh sách lớp); a pupil whose latest year result is retained carries a red **Ở lại lớp** tag beside the code. Search by name or code (diacritics ignored), sort by Điểm khảo sát, 50 per page, a **Lớp** select on each row (orange tint while "Chưa xếp"). Ticking rows shows a pill "Đã chọn N em, chuyển vào [lớp ▾]" for bulk moves.
  - Nothing is saved until **Xác nhận xếp lớp N em** in the sticky footer, which also shows the effective date; **Làm lại** clears the draft. No class for the grade → warning to create classes first; nobody waiting → success notice.
- **Danh sách lớp**: classes grouped by grade on the left (the inactive-class switch sits on top of that column; campus name only when the list mixes campuses), roster of the chosen class on the right with **Xếp bổ sung** (mid-year arrivals), chuyển lớp and rời lớp. When pupils are still waiting, an info alert on top links back to Chia lớp đầu năm.

### 9.9 Thời hạn nhập điểm (GRD-01, BR-31)

`/grd/grade-windows`, menu Điểm & đánh giá. The Principal edits; the Vice Principal reads only, with unlocks of their own campus. School Admin and Office Staff have no grade rights at all. The year select sits in the filter bar like the other grade screens; no explanatory notes on the page. The window locks both scores and conduct of the semester; there is no manual close step.

- **Semester cards**, one per semester side by side (plain white cards, no coloured edge): the semester name with a state pill ("Đang mở · còn N ngày", "Mở sau N ngày", "Đã hết hạn", "Khóa hẳn"), the entry window in large tabular digits `dd/mm/yyyy → dd/mm/yyyy`, and a **timeline bar**: grey = semester, green = entry window (it may run past the semester end), amber tick labelled *Hôm nay*.
  - **Đổi hạn** turns the card's footer into an inline range picker with **Đóng** / **Lưu** (dates outside the semester start … end + 30 days are disabled); **Về theo ngày học kỳ** appears when a custom window is set. A year whose results are approved shows a one-line success alert and no edit buttons.
- **Sổ đang mở lại riêng** card: title with an amber count, a default **Mở lại một sổ** button on the right (the same style as **Mở lại sổ** in the gradebook). Table: Sổ điểm (subject · class, sub-line semester · campus), Mở đến (date, sub-line "còn N ngày", amber when ≤ 1), Lý do, Người mở (name, sub-line time), and a small **Đóng sổ** button with confirm.
  - The open dialog: semester as a `Segmented` (Học kỳ I / Học kỳ II), Lớp grouped by grade (only classes in the published timetable), Môn of that class, **Mở đến hết ngày** with presets 3 / 7 / 14 / 30 ngày, Lý do (required).

### 9.10 Sổ điểm (GRD-01, GRD-04, BR-30)

`/grd/gradebook` (also opened directly with `?classId=&subjectId=&semesterId=`). The page title names the book: "Sổ điểm · Lớp 9A1 · Toán".

- **Filter bar shared by the grade screens**: year select, then the term as a `Segmented` (Học kỳ I / Học kỳ II here; Rèn luyện and Kết quả học tập add Cả năm), then narrow selects that show only names. Here: **Lớp** then **Môn**. Lớp: for a teacher, classes they teach first (group "Lớp tôi dạy"), then a homeroom class where they teach nothing ("Lớp chủ nhiệm"); for managers grouped by campus. Môn: subjects of that class; in a homeroom class the teacher's own subjects are grouped "Tôi dạy", the rest "Chỉ xem". Switching class keeps the subject when the new class has it. Groups only show when there are two or more.
- Above the grid the same white **class card** as Rèn luyện: term pill, campus, "N học sinh" and, when the viewer cannot enter scores in an open book, an amber "Chỉ xem" pill; on the right a state pill (Đang mở nhập điểm / Hiệu trưởng đã mở lại / Chưa tới hạn nhập / Đã hết hạn nhập / Năm học đã duyệt) and the entry window in bold tabular digits; the Principal gets a small **Mở lại sổ** button there when the book is locked. A locked book shows its one-line reason as an info alert.
- Grid: STT, Họ và tên (code below), TX1…TXn, Giữa kỳ, Cuối kỳ, and a right-fixed ĐTB học kỳ (red under 5.0). Score cells are `InputNumber` 0–10 step 0.1; comment-only subjects use Đạt / Chưa đạt selects. A changed cell turns amber until saved.
- Header actions for the teacher of the book: **Tải file mẫu** · **Nhập từ Excel** · **Bỏ thay đổi** (only when dirty) · primary **Lưu N ô**. Everyone else sees one **Xuất Excel** button (the same file).
- **Excel flow**: the file is the book itself — pupils, the book's columns and the scores already entered; cells the downloader may fill are white and unlocked, locked cells (STT, Mã HS, Họ và tên, ĐTB) are light grey — orange is reserved for required columns in import templates, which this file has none of; ĐTB học kỳ is a live formula. Blank cells are always ignored, so a teacher can fill one column at a time and an old file never erases scores. Importing validates the whole file: any bad cell rejects it and a dialog lists Dòng · Mã HS · Họ và tên · Lỗi. A valid file writes nothing yet — its changed cells are poured into the grid (amber) with a toast "Đã điền N ô từ file…", and the teacher reviews then presses **Lưu**.

### 9.11 Rèn luyện (GRD-02, BR-32)

`/grd/conduct`. The page title names the class: "Rèn luyện · Lớp 6A1". Filter bar (shared pattern, §9.10): year, `Segmented` Học kỳ I / Học kỳ II / Cả năm (opens on the current semester), a narrow class select showing only class names (homeroom class first; grouped by campus when several campuses are visible).

- **Class card** above the table, two rows. Row 1: identity pills — term (green), campus, "CN <homeroom teacher>", "N học sinh" — and on the right the state pill with the entry window. Row 2: "Đã xếp N/M" and, when editable and someone is unrated, one quick-fill button — **Xếp Tốt cho em chưa xếp** (semesters) or **Lấy theo HK II cho em chưa xếp** (year).
- Table: STT, Họ và tên, (Cả năm only) HK I and HK II level tags for reference, the level as four round one-tap buttons **T · K · Đ · CĐ** (filled green / blue / grey / red when chosen, tap again to clear, amber ring when changed), Nhận xét input, Nghỉ (ngày, nửa ngày ghi 0,5). Read-only viewers see level tags and plain comments.
- Header: **Bỏ thay đổi** and primary **Lưu N học sinh** for the homeroom teacher only.

### 9.12 Kết quả học tập (GRD-02, BR-32)

`/grd/results`, view only. The page title names the class: "Kết quả học tập · Lớp 6A1". Filter bar: the same as Rèn luyện (year, term I / II / Cả năm opening on the current semester, class select). Header: **Xuất Excel** (one sheet per visible class).

- **Class card** on top: the same identity pills (term, campus, CN, sĩ số; the year view adds Xuất sắc / Giỏi counts on the right in amber), then one stacked bar of the class's academic levels (green Tốt, blue Khá, grey Đạt, red Chưa đạt, pale "Chưa đủ điểm") with a legend of big counts below.
- Table: STT, Họ và tên, one narrow column per subject (average, red under 5.0, or Đ/CĐ tag), right-fixed Học tập, Rèn luyện, Nghỉ (ngày), and Danh hiệu for the year. In semester views the subject abbreviations in the header are green links opening that subject's gradebook.

### 9.13 Xét duyệt cuối năm (GRD-03, BR-33)

`/grd/year-review`. Filter bar: year and, when several classes are visible, the same narrow class select (clearable, "Tất cả lớp"). A homeroom teacher sees their class; after approval a subject teacher also sees pupils of other classes who must retake a subject they taught.

- A stage pill under the filters: **Dự kiến** (blue) before approval, **Đã duyệt kết quả năm** / **Đã duyệt sau hè** (green) after, followed by the time and approver.
- **Outcome tiles** in a grid: Lên lớp (green), Kiểm tra lại, Rèn luyện hè (amber), Ở lại lớp (red) and, before approval, Chưa đủ dữ liệu (red). Each tile is a toggle filter for the table (green border when on). Before approval, missing data shows one warning line listing classes with counts, e.g. "8A (3), 8B (1)".
- Table: Họ và tên (code · class below), Học tập, Rèn luyện, Nghỉ (ngày), Danh hiệu, Kiểm tra lại (**Nhập điểm / Sửa điểm** button when the viewer may enter at least one subject: the Principal for any subject, a teacher for subjects they taught the class that year; it opens a small table of failed subjects with the year average and a retest input, other subjects show their saved score read-only; others see the subjects or the new level), Rèn luyện hè (select Đạt / Chưa đạt for the homeroom teacher and Principal), and **Dự kiến / Kết quả** tag (Lên lớp, Ở lại lớp, Hoàn thành chương trình, Chờ xét hè, Chưa đủ dữ liệu).
- Header actions, Principal only and each only when allowed: primary **Duyệt kết quả năm**, primary **Duyệt sau hè**, **Hủy duyệt** (danger confirm).

### 9.14 Kết quả học tập của em (GRD-05, BR-35)

`/grd/my-results`, a top-level menu item **Kết quả học tập** for Student and Parent, view only. The page reads like a report card, not an admin table. Title "Kết quả học tập" (Parent: "Kết quả học tập của con"). Filter bar: child select (Parent with two or more children), year select (when the pupil has several years), and the shared term switch **Học kỳ I · Học kỳ II · Cả năm**, opening on Cả năm once the year is approved, otherwise on the latest term that has marks.

- **Sheet head** (white card): the pupil's name large, pills for term, class and year on the left; on the right round **stamps** with a double ring, tilted slightly like an ink stamp: Học tập and Rèn luyện coloured by level (green Tốt, blue Khá, grey Đạt, red Chưa đạt) and an amber Ngày nghỉ stamp with the count (half days as 0,5). While the term is still open (or, for Cả năm, before the Principal approves) the level stamps are empty dashed circles reading "Chưa chốt".
- Year view after approval adds a row under a dashed rule: the outcome pill (Lên lớp green, Hoàn thành chương trình blue, Ở lại lớp red, or amber Chờ xét hè with Kiểm tra lại / Rèn luyện hè tags and the summer conduct result), and the title on the right (Học sinh Xuất sắc gold, Học sinh Giỏi green). The Học tập stamp shows "Sau kiểm tra lại: …" under it when the level was re-rated.
- **Homeroom comment** as a quote on a sunken band with "Giáo viên chủ nhiệm" under it, only once the level is shown.
- **Subjects table**: Môn, Thường xuyên (one pill per column, "—" when empty), Giữa kỳ, Cuối kỳ, Trung bình môn in bold (red under 5.0; comment subjects Đ / CĐ pills and an Đạt / Chưa đạt tag). Cả năm: Môn, Học kỳ I, Học kỳ II, Cả năm and, when some subject must be retaken, Kiểm tra lại.

---

## 10. Responsive and accessibility

MSMS web is a workstation UI. **Do not build a mobile layout.** Minimum breakpoint **1280px**; below it render a "use a wider screen" notice instead of letting the layout break.

- Every action reachable by keyboard; focus ring always visible.
- Color is never the sole signal — badges always carry text.
- Minimum text contrast 4.5:1.

---

## 11. Out of scope

| Excluded | Reason |
| --- | --- |
| Tailwind alongside AntD | Two resets and two spacing systems; debugging cost exceeds benefit |
| A second UI library (shadcn, MUI) | Duplicate role, divergent theming |
| Dark mode | Doubles tokens and QA; not an assessment criterion |
| Complex animation | Only short transitions: 150ms hover, 180ms tile lift, 200–240ms floating bar and page enter, 280ms sliding sider pill, the slow pulse of the current-period dot; all off under `prefers-reduced-motion` |
| Illustration | Empty states are one short sentence; no stock or hand-drawn illustration |

Only one additional library is permitted: `lucide-react` (icons). Charts are drawn with the `bd-` kit (§9.4), no charting library. Fonts come from `@fontsource` packages (Be Vietnam Pro, Montserrat for the wordmark).

---

## 12. Shared component registry

Check here before writing any UI. Everything below already exists; use it as-is.

| Need | Use | Location |
| --- | --- | --- |
| Page title block + actions | `PageHeader` | `shared/components/` |
| KPI tile in a bento grid | `StatCard` (`variant="accent"` once per screen) | `shared/components/` |
| Filter toolbar above a table | `FilterBar` (fixed control widths; `Segmented` quick filter first) | `shared/components/` |
| Table | `DataTable` (skeleton, empty state, pagination with total) inside `Card className="table-card"` | `shared/components/` |
| Person row | `PersonCell` | `shared/components/` |
| Status | `StatusBadge` | `shared/components/` |
| Row action icons | `RowActions` | `shared/components/` |
| Stat tiles on a catalog screen | `StatStrip` + `StatCard` | `shared/components/` |
| Create / edit form | `FormModal` (`variant="drawer"` for long forms) | `shared/components/` |
| Address (tỉnh / phường / số nhà) | `AddressInput` | `shared/components/` |
| Avatar (photo or initials) | `PersonAvatar` | `shared/components/` |
| Wordmark | `BrandLogo` | `shared/components/` |
| Width guard below 1280px | `MinWidthGuard` | `shared/components/` |
| Bảng điều khiển charts, tiles, panels | `BoardKit` (`Tile`, `Trend`, `Ring`, `Donut`, `HBars`, `Seg`…) | `features/adm/components/` |
| In-page alert | `InlineAlert` | `shared/components/` |
| File picker, import errors | `FileButton`, `ImportErrorPanel` | `shared/components/` |
| Pre-login screen | `AuthLayout` | `app/` |
| Quick screen search (Ctrl+K) | `CommandPalette` | `app/` |

Full-width form controls (`DatePicker`, `InputNumber`, `TimePicker`) inside a form use `style={{ width: '100%' }}` — the only inline style allowed on a shared control. Any other one-off spacing goes in the feature's own `.css`.
