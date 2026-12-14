# Formosa 設計語言（Formosa Sport Companion → formosa-vr）

從 **Formosa Sport Companion**（手機 App，React Native，Figma「Companion UI v3 - C」）與 **Formosa Sports 大螢幕遊戲 UI**（Godot）萃取的視覺語言，供 MR Rehabilitation Scene 與 MR Control Web 套用。數值皆讀自原始碼，未自行發明。

來源（唯讀，未修改）：

| 來源 | 檔案 |
|---|---|
| Companion v3-C tokens | `pttangent/formosa-sports` → `companion/src/sports/v3/theme.ts`（註明「Every value here is read from that [Figma] file」） |
| Companion 元件 | `companion/src/sports/v3/ui.tsx`（Press / BigButton / Chip / BottomNav / NoticeCard / ToastPill）、`screens/Home.tsx`、`layout.ts`、`Icon.tsx` + `lucide.ts`、`feedback.ts`、`tv.tsx` |
| Companion 驗收紀錄 | `companion/docs/validation/companion-v3c-20261119/README.md` |
| 大螢幕 v2 規格 | `CharacterStudio/formosa-sports/game/ui/style.gd`（Visual spec v2, 1920×1080） |
| 大螢幕元件 | `game/ui/pill.gd`、`sport_card.gd`、`title_band.gd`、`veil.gdshader`、`pop/pop.gd`、`pop/motion.gd` |
| 舊版 Godot theme | `game/ui/kit/default_theme.tres`、`kit/ui_kit.gd`（v1 綠／奶油色系，已被 v2 取代，僅供參考） |

> 一句話：**暖奶油底、單一橘色漸層強調、大圓角膠囊、實心「唇邊」硬陰影、粗黑圓體中文、場景永遠是主角。**

---

## 1. 色彩 tokens

### 1.1 Companion v3-C（手機，主要規格；`theme.ts` 的 `c`）

| Token | Hex | 角色 |
|---|---|---|
| `page` | `#FEF8F4` | 頁面底色（最淺暖白） |
| `card` | `#FEEEDD` | 卡片／底部導覽列底色 |
| `inner` | `#FFE3CC` | 卡片內層、soft 按鈕、計數 tag 底 |
| `accent` | `#FD8D33` | **唯一主強調色**：主按鈕、選中 tab、頭像、P1 標記 |
| `accentDrop` | `#D56B26` | accent 元件的唇邊（硬陰影） |
| `accentSoft` | `#FEAA66` | PRO 徽章、hero kicker 字 |
| `cardDrop` | `#E8CFBC` | 卡片／白色圓鈕唇邊 |
| `pillDrop` | `#E0C6B0` | 白色圓形 icon 底座唇邊 |
| `ink` | `#474747` | 主文字（不是純黑） |
| `muted` | `#80756E` | 次要文字、未選 tab icon |
| `action` | `#954900` | 文字連結（「管理設備」）、outline 按鈕字 |
| `actionInk` | `#653000` | 深 action 文字 |
| `chip` | `#F0E5DD` | 中性 chip 底 |
| `grey` / `greyDrop` / `greyInk` | `#D2C4BC` / `#B6A298` / `#FFFFFF` | 未連線感測器卡 |
| `disabled` / `disabledInk` | `#EDE3DA` / `#80756E` | 停用按鈕（唇邊 `#DACDC2`） |
| `success` / `successSurface` | `#28643B` / `#E1F1DF` | 已校準、已完成 |
| `live` / `liveSurface` | `#00C213` / `#00C21322` | 已連線（亮綠點） |
| `red` / `redSurface` | `#BA1A1A` / `#FFE2DD` | 錯誤、通知紅點 |
| `white` | `#FFFFFF` | 主按鈕字、toast 底 |
| `scrim` | `#3B2A1D` | 暖深色遮罩 |
| `heroScrim` | `#2A1A0ECC` | hero 圖下方文字底（80% 暖黑） |
| `qrBg` | `#26211D` | QR 掃描頁底 |
| `teamA` / `teamB` | `#FF6A13` / `#22345C` | 隊伍色（橘／海軍藍） |

提示語氣色（`notice`，色只出現在實心圓徽章，文字一律 ink）：

| Tone | bg | drop | Lucide icon |
|---|---|---|---|
| `info` | `#FD8D33` | `#D56B26` | `info` |
| `ok` | `#1FA83A` | `#16802B` | `check` |
| `warn` | `#FFA51F` | `#D9850F` | `triangle-alert` |
| `bad` | `#B3261E` | `#86190F` | `x` |
| `test` | `#FD8D33` | `#D56B26` | `flask-conical` |

### 1.2 大螢幕 v2（Godot `style.gd`，1920×1080）

| Token | 值 | 角色 |
|---|---|---|
| `INK` | `#3B3330` | 主文字 |
| `INK_SOFT` | `#8A7C74` | 次要文字、停用字 |
| `PILL` | `#FBF7F2` | 中性膠囊／卡片底 |
| `PILL_EDGE` | `#EADFD4` | 膠囊 1 px 邊線 |
| `PANEL` | `rgba(255,251,246,0.94)`（`#FFFBF6` @94%） | 半透明暖白面板 |
| `LINE` | `rgba(61,59,69,0.16)` | 分隔線（2 px） |
| `ACCENT_A` | `#FF8A3D` | 漸層左端 |
| `ACCENT_B` | `#F2414F` | 漸層右端 |
| `DISABLED` | `#E3E2DF` | 停用／鎖定膠囊 |
| `CAPTION` | `rgba(255,249,241,0.95)` | 暖奶油字幕帶（禁用深色帶） |
| `ARCHERY` / `BOWLING` | `#F2832B` / `#E9603A` | 運動主題色（只用橘系，不用綠） |
| 標題帶次條紋 | `#FFC16B` | title_band 第四條細線 |

### 1.3 Broadcast / HUD kit（遊戲中 HUD，手機與大螢幕共用；`theme.ts` 的 `tv`、`pop.gd`）

| Token | 值 | 角色 |
|---|---|---|
| `tv.o` / `TV_O` | `#FF6A13` | HUD 橘色斜帶 |
| `tv.o2` | `#FF9A2E` | 橘帶亮端 |
| `tv.navy` / `NAVY` | `#14213D` | 海軍藍帶、pill |
| `tv.navy2` | `#22345C` | 次海軍藍 |
| `tv.line` | `#DDE1E8` | 細線 |
| `tv.lock` / `lockInk` | `#C9CED8` / `#6C7486` | 鎖定 pill |
| `tv.shadow` | `rgba(20,33,61,0.5)` | 海軍藍位移陰影 |
| `tv.scrim` | `rgba(20,33,61,0.55)` | HUD 遮罩 |
| pop `O` / `O2` / `Y` | `#FF8A00` / `#FFB000` / `#FFE14D` | 彈出按鈕橘→黃 |
| pop `LIP` / `INK` / `CREAM` | `#C95F00` / `#4A2A12` / `#FFF8EC` | 彈出按鈕唇邊、字、底 |

### 1.4 漸層強調（gradient accents）

- **主漸層**：`ACCENT_A #FF8A3D` → `ACCENT_B #F2414F`，**水平、左→右**，依頂點 x 線性內插（`draw_gradient_rrect`）。只用在「目前焦點」：focused pill、focused sport card 名稱帶。全畫面同時只有一個漸層物件。
- **焦點光暈**：`rgba(255,92,71,0.35)`（pill）／`rgba(255,102,77,0.45)`（card），shadow size 14–18。
- **按下**：兩端各 `darkened(0.12)`。
- **標題雙色字**：品牌名前半 `ACCENT_A.darkened(0.08)`、後半 `ACCENT_B`，10 px 白描邊 + `rgba(26,26,51,0.12)` 下移 5 px 陰影。
- **HUD 帶**：`#FF6A13 → #FF9A2E`。
- 手機 Companion 本身**不用漸層**，只用實心 `accent`；漸層是大螢幕焦點語彙。

---

## 2. 字型

| 用途 | 字型 | 檔案位置 | 授權 |
|---|---|---|---|
| 大螢幕 UI 全部文字 | **jf open 粉圓 2.1**（jf-openhuninn） | `CharacterStudio/formosa-sports/game/assets/ui/fonts/jf-openhuninn-2.1.ttf`（4.9 MB）；授權 `game/assets/ui/fonts/OFL.txt` | SIL OFL 1.1（justfont；漢字部分衍生自 Kosugi Maru，Apache-2.0）。保留字型名 “open huninn”、“huninn” |
| Companion 手機（Figma 指定） | **Noto Sans TC**（系統字，weight 500–900） | 手機用系統 CJK；Godot 另有 `game/assets/ui/fonts/NotoSansTC-VF.ttf`（11.9 MB，`OFL_notosanstc.txt`） | SIL OFL 1.1 |
| HUD 數字／拉丁字 | **Archivo Italic**（900/700 靜態） | `companion/src/web/fonts/ArchivoTV700.ttf`、`ArchivoTV900.ttf`；Godot `Archivo-Italic-VF.ttf` | SIL OFL 1.1（`OFL_archivo.txt`） |
| 彈出按鈕拉丁字 | Baloo 2 | `game/assets/ui/fonts/Baloo2-VF.ttf` | SIL OFL 1.1 |

**本專案已複製**：`Assets/Fonts/jf-openhuninn-2.1.ttf` + `Assets/Fonts/jf-openhuninn-2.1-OFL.txt`（原 OFL.txt 全文，含 Kosugi Maru / Varela Round / jf open huninn 版權宣告）。轉發時必須隨附該授權檔，不可單獨販售字型檔，改作不可沿用 “huninn” 名稱。

粗細：Godot 以 `FontVariation.variation_embolden` 模擬：內文段落 0.25、label 預設 0.45、按鈕 0.55、卡片標題 0.6、品牌標題 0.9。手機 Noto 用 `f.black 900 / heavy 800 / bold 700 / semi 600 / medium 500`，**標題與按鈕一律 900**。

---

## 3. 字級（type scale）

### 手機（390×844 設計框；平板 sw ≥ 600 dp 放大）

| 角色 | size / weight | 平板 |
|---|---|---|
| Hero 標題 | 22 / 900，白 | — |
| 頁面標題（BackHeader） | 20 / 900 | 24 |
| 卡片標題、使用者名稱 | 20 / 900 | — |
| 區段標題 `section` | 19 / 900（`sectionSmall` 18） | 21 |
| 主按鈕字 | 15 / 900 | 17 |
| Notice 標題 | 15 / 900 | — |
| Toast | 14 / 800 | — |
| 內文 / notice body | 13 / 600，行高 19 | — |
| Tab 文字 | 13 / 700 | 15 |
| Chip / 連結 / count tag | 12 / 800 | 13–14 |
| Kicker（英文小標，如 TRAINING） | 11 / 800，letterSpacing 0.4，accent 色 | — |
| 副標 | 11 / 600 | — |

### 大螢幕（1920×1080）

| Token | px | 角色 |
|---|---|---|
| 品牌標題 | 92（中/日）／84（英） | title_band |
| `T_TITLE` | 36 | 畫面標題 |
| 卡片名稱 | 30 | sport_card |
| `T_BUTTON` | 28 | pill |
| `T_BODY` | 24 | 內文，段落 line_spacing +6 |
| `T_SMALL` | 19 | 地點、說明 |

原則：**小而中粗的字**（對照 Switch Sports 研究），大量留白，不用巨大字。數字可用 Archivo Italic 900（`num()`），中文保持直立 Noto／粉圓。

---

## 4. 圓角（radius）

| 元素 | 手機 | 大螢幕 |
|---|---|---|
| 按鈕、chip、tab pill、toast、tag | `999`（完整膠囊） | pill：`height/2` |
| Hero 卡 | 26 | — |
| 一般卡片／feature 卡 | 24（內層 22） | sport_card 22（焦點白圈 27） |
| Notice 卡 | 20（inset 16） | — |
| 平板 rail tab | 18 | — |
| 面板 panel | — | 26（`flat()` 預設 22） |
| 底部導覽列 | 32（高 64 的一半） | — |
| 圓鈕（back / bell / 頭像） | 圓形 40–50 | — |
| 進度條、slider | — | 5–7 |

沒有直角元件；`corner_detail = 12` + anti-aliasing。

---

## 5. 間距（spacing）

- 手機頁面左右 `PAGE_X = 16`（平板直 24、橫 28）；頁首距頂 `PAGE_TOP = 60`（實作改用 safe-area insets）。
- 首頁區塊間距 `gap 14`（刻意大於 4 px 唇邊，避免陰影黏到下一塊）；layout 一般 gap：手機 8、平板直 14、平板橫 18。
- 卡片內 padding：notice 14、feature 外 8 + 內 10、hero scrim 14；chip 左右 9（平板 12）。
- 按鈕：高 50（平板 56）、左右 padding 18、icon 與字 gap 6；hero 內按鈕高 44。
- 觸控目標 ≥ 44（Android 48）；不足用 `hitSlop` 補。
- 大螢幕：panel padding 32、`vbox/hbox` 預設 separation 12、pill 300×54、sport_card 380×250；整體「lots of air」。

---

## 6. 陰影與層次（elevation）

**手機 — 實心「唇邊」（lip）**：每個凸起元件都有 `boxShadow: 0 4px 0 0 <dropColor>`（Figma dropShadow y 4, blur 0），是整個形狀的實心下移複本（圓鈕也是圓形唇邊）。

| 元件 | 唇邊色 | y |
|---|---|---|
| 主按鈕 | `accentDrop #D56B26` | 4 |
| soft 按鈕 | `#F2CDAE` | 3 |
| 停用按鈕 | `#DACDC2` | 3 |
| 卡片、導覽列、白圓鈕、toast | `cardDrop #E8CFBC` | 4 |
| 白色 icon 底座 | `pillDrop #E0C6B0` | 3 |
| toast 徽章 | tone drop | 2 |

按下：元件下沉 `lipY/2`、唇邊減半（最少 1）。無唇邊元件按下 `scale .97`、opacity .8。**不使用模糊投影**。

**大螢幕 — 柔和投影**：pill 投影 size 8、`rgba(0,0,0,0.10)`（焦點 +0.06）、offset (0,4)；panel 18 / 0.10；sport_card 12 / 0.18（焦點 0.28）。v1 theme 卡片：size 8、offset (0,6)、`rgba(31,46,23,0.12)`。

**HUD — 海軍藍位移陰影**：斜帶外 3 px 白框 + `(4,5)` 位移 `rgba(20,33,61,0.5)` 硬影。

**背景**：選單出現時場景不隱藏，做模糊 + 暖色淡紗（`veil.gdshader`：灰化 15%，混 `#FFF3E6` 42%，「brighter, never dark」）。

---

## 7. 元件解剖

### 7.1 Panel（大螢幕）
`PANEL` 94% 暖白、圓角 26、padding 32、柔投影 18/0.10；內容 vbox separation 12；分隔線 `LINE` 2 px。永遠不用深色面板／深色字幕帶。

### 7.2 Pill（大螢幕選單 `pill.gd`，300×54）
- **normal**：`PILL #FBF7F2` 底 + 1 px `PILL_EDGE`、柔投影、字 `INK` 28 px embolden 0.55 置中。
- **focused**：0.14 s 漸入（cubic out）；`ACCENT_A→ACCENT_B` 漸層填滿、紅橘光暈、上緣 2 px 白色高光線（35%）、字變白；左端外側 13 px 白圓 + `ACCENT_B` 三角箭頭 chip。
- **pressed**：下沉 2 px、漸層 darken 12%、投影縮小。
- **disabled / locked**：`DISABLED #E3E2DF`、字 `INK_SOFT`；locked 在焦點時加 3 px `ACCENT_A` 邊 + 鎖頭 icon（仍可選、可看說明）。
- 滑鼠 hover 即取得焦點（遙控器/指標一致）。

### 7.3 Button（手機 `BigButton`）
膠囊 999、高 50、可選左側 Lucide icon 18 px + 15/900 字。
- `primary`：`accent` 底、白字、`accentDrop` 唇 4。
- `soft`：`inner` 底、`accent` 字、唇 `#F2CDAE` 3。
- `outline`：2 px `accent` 邊、`page` 底、`action` 字、無唇。
- `muted`（停用）：`disabled` 底、`disabledInk` 字；停用時點擊播 denied 音。
- 白底 accent 字的次按鈕（hero「單人遊玩」）：白、14/900。
- 頂部圓鈕（back / bell / scan）：40–44 圓、`card` 底、`cardDrop` 唇、ink 20 px icon；通知紅點 9 px `red`。

### 7.4 Chip / Tag
高 24、膠囊、左右 9、6 px 圓點 + 12/800 字；底／字色成對：ok `successSurface/success`、neutral `chip/muted`、warn `inner/action`、live `liveSurface/live`、bad `redSurface/red`。CountTag 高 26 `inner` 底 `action` 字。NoticeTag 實心 tone 底白字 12/900。

### 7.5 Card
- 手機卡：`card` 底、圓角 20–24、`cardDrop` 唇 4；內層 `inner` 圓角 22；標題 20/900 ink，副標 11/600 muted，右下 30 px accent 圓形箭頭鈕。
- 選中／已連線的感測器卡：整張 `accent` 底白字；未連線 `grey` 底。
- 空位：虛線框「待綁定／空位」。
- Hero：圖片滿版、圓角 26，下方 `heroScrim` 文字帶（kicker accentSoft → 22 標題 → 11 副標 → 按鈕列）。
- Notice 卡：`card` + 唇、左側 40 px 白圓（tone 色 icon，`pillDrop` 唇 3）、標題 15/900 + body 13/600 muted。**禁止淡色底框 + 彩色字**。
- 大螢幕 sport_card（380×250）：`PILL` 底圓角 22、上 70% 圖片（圓角遮罩）、下 30% 名稱帶；焦點時名稱帶變主漸層、字變白、外加 5 px 白圈 + 紅橘光暈、`scale 1.08`（TRANS_BACK）。

### 7.6 導覽
底部導覽：高 64、圓角 32、`card` 底 + 唇；選中項為 44 高 `accent` 膠囊（白 icon 19 + 13/700 字），未選為 23 px muted icon only。平板橫向改左側 96 px rail。

### 7.7 Title band（大螢幕品牌）
白色微彎帶（97% 白）由下滑入，上下各兩條細弧線（`ACCENT_A` 5/3 px、`ACCENT_B` 4 px、`#FFC16B` 2.5 px），品牌字雙色 + 白描邊。

### 7.8 HUD band（遊戲中）
斜切多邊形（banner `4%…96%`、pill 平行四邊形 `6%…94%`）、3 px 白框、海軍藍位移影；橘帶白 900 字 + 海軍藍字影；數字 Archivo Italic。

---

## 8. 圖示與插畫

- **圖示**：Lucide（ISC），24 grid、stroke 2、round cap/join、單色；常用 `house / chart-column / user / book-open / arrow-left / bell / scan-qr-code / info / check / triangle-alert / x / play / circle-check / chevron-right / volume-2`。尺寸 18–23（手機）；顏色只用 ink、muted、white 或 accent。
- 狀態 icon 放在**實心圓徽章**中（tone 色底白 icon，或白底 tone 色 icon）。
- **插畫**：柔和 3D 卡通人物（短髮台灣女孩、白／橘運動服、圓潤比例，類 Pixar 渲染），去背 PNG 疊在卡片右上溢出；台灣原生動物「精靈」（黑熊、雲豹、梅花鹿、獼猴、台灣藍鵲、水獺、黑面琵鷺）可換裝（斗笠、客家衫等）。
- 場景圖（射箭／保齡球／撈魚／騎馬）作 hero 與 sport card，暖色調黃昏光。
- 自繪向量元件（Godot `_draw`）保持任意解析度清晰；「研究過參考的樣式，但自己畫」。

---

## 9. 文案語氣

- 繁體中文為主（另有 en / ja / ko / th / ms），**短、口語、直接動作**：「掃描加入多人」「單人遊玩」「我準備好了」「管理設備」「離開」。
- 狀態用 2–3 字詞 + 點：「已連線」「已校準」「未校準」「等待開始」「等待加入…」。
- 指示具體到身體動作：「用右前臂瞄準」「先放開雙手，再一起握緊開始拉弓」「請重新穿戴」。
- 阻擋時說明條件而非錯誤：「完成遊戲校準後才能準備」。尚未開放：「此功能即將開放」；示例資料標明「（示例資料）」。
- 英文 kicker 全大寫小字（FORMOSA SPORTS、TRAINING、DETECT）＋中文大標。
- 不責備使用者、不用驚嘆號堆疊；遊戲中鼓勵短句（「換腳！」）。

---

## 10. 動態（motion）

| 項目 | 規格 |
|---|---|
| Pill 焦點 | 0.14 s，TRANS_CUBIC ease-out |
| Sport card 焦點 | 光暈 0.16 s cubic out；scale → 1.08，0.18 s TRANS_BACK（輕微回彈） |
| 按下 | 下沉 2 px（大螢幕）／`lipY/2`（手機），立即 |
| 底部導覽 | 選中膠囊從前一 tab 滑過去並伸縮寬度（spring speed 16, bounciness 7，約 320 ms、4–6 px overshoot）；新 icon scale .7→1、文字淡入並從 6 px 滑入，延遲 60 ms |
| HUD band | 從所屬側 wipe-in 0.45 s `cubic-bezier(.2,.9,.3,1)`；內容 0.5 s 延遲 0.12 s `cubic-bezier(.2,1.4,.4,1)` |
| Float 分數 | 上浮 1.2 s |
| 其他 token（assistant theme） | enter 220、layout 260、squash 90、count 240、ripple 640 ms；ease `out cubic` |
| 減少動態 | 系統 reduce-motion 時直接跳到終點 |
| 回饋 | 每次按下播 Kenney CC0 `ui_press` + 10 ms 震動；失敗 `ui_denied` + 30 ms；可在個人頁關閉音效 |

---

## 11. Do / Don't

**Do**
- 暖奶油底（`#FEF8F4` / `#FBF7F2`）＋ 唯一 accent 橘；一個畫面只有一個「焦點」用漸層。
- 所有可按元件用膠囊或大圓角，並有實心唇邊（手機）或柔投影（大螢幕）；按下要看得到下沉。
- 文字用 ink `#474747` / `#3B3330`，不用純黑；標題 900 粗。
- 讓場景當主角：選單蓋在模糊 + 淡暖紗的實景上。
- 狀態色放在實心圓徽章／圓點裡，正文保持 ink。
- 觸控目標 ≥ 44–48，區塊間距大於唇邊高度。

**Don't**
- 不用深色面板、深色字幕帶、黑底（HUD 遮罩與 QR 頁除外）。
- 不用綠色當主題色（綠只表示「成功／已連線」）。
- 不用淡色底框配彩色正文的提示框。
- 不用模糊大陰影、細線框卡片、直角。
- 不同時出現多個漸層或多種強調色。
- 不用巨大字或全大寫中文式排版；不在圖片下壓文字（檢查 en/ja 長度）。

---

## 12. 套用到 formosa-vr（建議對照）

| formosa-vr 位置 | 建議 |
|---|---|
| MR Control Web（`Assets/Resources/ControlWeb/index.html`） | 直接用 §1.1 CSS 變數、§7.3 按鈕、§7.4 chip、§6 唇邊 `box-shadow: 0 4px 0 0 var(--card-drop)`；字型 Noto Sans TC → 粉圓 web font（另行載入）。 |
| MR Rehabilitation Scene 世界空間 UI | 採大螢幕 v2：`PANEL` 94% 暖白面板、`PILL` 膠囊、焦點主漸層 + 1.08 放大、`Assets/Fonts/jf-openhuninn-2.1.ttf`（TMP SDF，CJK 需 fallback/動態 atlas）。 |
| 手部互動回饋 | 對應 §10：按下下沉、0.14 s 焦點漸入、短 UI 音 + 觸覺。 |

參考截圖（Companion v3-C 實機／瀏覽器驗收）：見 `companion/docs/validation/companion-v3c-20261119/`（`device_033/sheet_a.png`、`e2e/e00_home.png`、`e2e/e02_room_selected.png`、`e2e/e06_game.png`）。
