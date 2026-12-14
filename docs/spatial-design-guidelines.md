# 空間設計準則（Spatial Design Guidelines）— Formosa MR 復健

適用：Quest 3 · Mixed Reality（passthrough）· 裸手 hand tracking · 坐姿病患 · 真實桌面 · 治療師由 **MR Control Web** 遠端操控。
本文件整理五大平台官方設計文件，再收斂成本專案 **MR Rehabilitation Scene** 的具體規則。

> 標記說明：每條規則後的連結為官方來源。標 **〔本專案〕** 的數值是我們依官方規則推導、針對中風病患調整後的建議值，官方文件並未直接寫出。
> 調查日期：2026-12。官方頁面會改版，引用前請重新核對。

---

## 0. 單位換算（先看這段，後面的數字才有共同語言）

| 單位 | 定義 | 換算（約略） | 來源 |
|---|---|---|---|
| Apple **pt**（visionOS） | 角度單位，不是像素 | 1280 pt 寬視窗放在 2 m 處，視寬約 3 m → 1 pt ≈ 0.067°；**60 pt ≈ 4°** | [Windows](https://developer.apple.com/design/human-interface-guidelines/windows)、[Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout) |
| Meta **dp**（panel scale） | 面板密度單位 | **48 dp ≈ 22 mm @ 0.42 m ≈ 3° FOV** | [Designing accessible VR](https://developers.meta.com/horizon/resources/design-accessible-vr/)、[Hands UI best practices](https://developers.meta.com/horizon/design/hands-ui-best-practices/) |
| Android XR **dp → dmm** | dmm = distance-independent millimeter（角度單位） | 系統用 0.868 dp-to-dmm；1.75 m 處 1024 dp ≈ 1556 mm → 1 dp ≈ 0.05° | [Visual design](https://developer.android.com/design/ui/xr/guides/visual-design) |
| PICO **dp/dmm** | 同 Android 的 dmm 概念，系統自動換算 | 互動熱區 56 dp | [PICO Unit](https://developer.picoxr.com/document/spatial-design/unit/) |

**換算公式〔本專案〕**：實際尺寸 = 2 × 距離 × tan(角度 / 2)。距離 0.5 m 時 1° ≈ 8.7 mm，3° ≈ 26 mm，4° ≈ 35 mm，5° ≈ 44 mm。
Unity 中一律用 **公尺 + 角度** 思考，UI 元件尺寸由「預期觀看距離 × 目標角度」反推，不要直接搬手機的 px。

---

## (a) 跨平台共識表

| 項目 | Apple visionOS | Meta Horizon OS (Quest) | Android XR | PICO OS 6 | Steam / SteamVR | **共識 → 本專案採用** |
|---|---|---|---|---|---|---|
| 一般閱讀面板距離 | 閱讀內容「至少 1 m」；第一個視窗約 2 m 前方 [Eyes](https://developer.apple.com/design/human-interface-guidelines/eyes)、[Windows](https://developer.apple.com/design/human-interface-guidelines/windows) | MR 內容約 1 m、略低於視線；間接互動 0.8–3 m [MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/)、[Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/) | 生成於 1.75 m；可動範圍 0.75–5 m；0.75–1.75 m 間尺寸不變 [Spatial UI](https://developer.android.com/design/ui/xr/guides/spatial-ui) | Planar window 預設 1.75 m [PICO Window](https://developer.picoxr.com/document/spatial-design/window/) | 無官方數值（SteamVR 文件只談 runtime 設定）[SteamVR](https://partner.steamgames.com/doc/features/steamvr/info) | 純閱讀提示 **0.75–1.0 m**（坐姿桌面情境下取下限，見 d 節） |
| 直接觸碰（poke）面板距離 | 直接手勢只用於「近處、短時間」物件 [Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout) | **42–46 cm** 最佳；**避開 0.5–0.8 m 中間距離** [Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/)；直接互動 2D 視窗約 45 cm [MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/) | 依互動方式決定距離與尺寸 [Considerations](https://developer.android.com/design/ui/xr/guides/considerations) | 近距離用直接觸碰，內容放在手可及範圍 [Motion-based interaction](https://developer.picoxr.com/document/spatial-design/motion-based-interaction/) | — | 可觸碰元件 **≤ 0.46 m**（從眼睛量），且必須在桌面上 |
| 最小觸控目標 | **60×60 pt**（≈4°）；中心距 ≥ 60 pt、間隔 ≥ 16 pt [Buttons](https://developer.apple.com/design/human-interface-guidelines/buttons)、[Eyes](https://developer.apple.com/design/human-interface-guidelines/eyes) | Hit area **48 dp**（≈22 mm，≈2.5–3°）；主要控制 **60 dp**；間距 **12 mm** [Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/)、[Hit targets](https://developers.meta.com/horizon/design/styles_inputs_hit_targets/)、[Touch BP](https://developers.meta.com/horizon/design/touch_bp/) | 建議 **56 dp**、圖示 48 dp、間距 ≥ 8 dp [Visual design](https://developer.android.com/design/ui/xr/guides/visual-design) | 互動熱區 **56 dp** [PICO Unit](https://developer.picoxr.com/document/spatial-design/unit/) | — | 一般使用者 ≥ 3°；**中風病患 ≥ 5°（0.45 m 處 ≈ 40 mm），間距 ≥ 15 mm**〔本專案〕 |
| 最小文字 | 預設 17 pt、最小 12 pt [Typography](https://developer.apple.com/design/human-interface-guidelines/typography) | 最小 14 px、舒適閱讀 18 px 以上 [Typography](https://developers.meta.com/horizon/design/styles_typography/) | ≥ 14 dp、字重 ≥ normal [Visual design](https://developer.android.com/design/ui/xr/guides/visual-design) | 最小 12 sp；CJK ≤ 17 sp 用 Medium，不要用 Bold [PICO Typesetting](https://developer.picoxr.com/document/spatial-design/layout/) | Steam 只把 Adjustable Text Size 列為無障礙功能 [Accessibility features](https://partner.steamgames.com/doc/accessibility_features) | 正文字高 **≥ 1.5°**（0.8 m 處中文字高 ≈ 21 mm）、標題 ≥ 2.5°，Medium 以上〔本專案〕 |
| 舒適視野（view cone） | 重要內容置中；偏好水平佈局，避免垂直佈局造成頸部負擔 [Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility) | 字幕放在 40° FOV 的上/下緣 [Accessible VR](https://developers.meta.com/horizon/resources/design-accessible-vr/)；周邊內容迫使頭頸大幅轉動 [Comfort](https://developers.meta.com/horizon/design/comfort/) | 內容放在中央 **41°**；面板中心低於視線 **5°** [Spatial UI](https://developer.android.com/design/ui/xr/guides/spatial-ui) | 核心內容水平 **±33.5°（上限 ±42°）**、垂直 **±20°（上限 ±22.5°）** [PICO Design](https://developer.picoxr.com/document/spatial-design/) | — | 以「**頭自然低頭看桌面**」時的視線為中心，提示 + 工作區同在 **±20° 垂直**內 |
| 跟隨行為（follow） | **不要把內容綁在頭上**（head-anchored 讓人困住、不適）[Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout) | 減少 head-locked；必要時用 smoothing 跟隨或錨定到空間 [MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/)；面板只更新 pitch/yaw、固定 roll [Hands 3D](https://developers.meta.com/horizon/design/hands-3d-best-practices/) | 面板留在原地；passthrough 下可錨定到桌子 [Spatial UI](https://developer.android.com/design/ui/xr/guides/spatial-ui) | 動態縮放維持固定 FOV [PICO Unit](https://developer.picoxr.com/document/spatial-design/unit/) | — | **全部 world-locked 錨到 TableAnchor**；零 head-locked |
| 角度縮放 | 互動內容用 dynamic scale [Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout) | 面板沿 z 移動時保持角尺寸 [Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/) | 0.75–1.75 m 之間自動維持尺寸 [Spatial UI](https://developer.android.com/design/ui/xr/guides/spatial-ui) | 同上 [PICO Window](https://developer.picoxr.com/document/spatial-design/window/) | — | 文字面板用角度縮放；**桌面物件用真實尺寸（fixed scale）** |
| 畫面更新率 | — | — | 至少 72 fps [Considerations](https://developer.android.com/design/ui/xr/guides/considerations) | — | SteamVR 提供 Motion Smoothing [SteamVR](https://partner.steamgames.com/doc/features/steamvr/info) | 鎖定 **72 Hz 以上**、不掉幀 |
| 對比 | 盡量提高文字與背景對比 [Typography](https://developer.apple.com/design/human-interface-guidelines/typography) | 文字 4.5:1、大字/UI 3:1、不可只靠顏色 [Accessible VR](https://developers.meta.com/horizon/resources/design-accessible-vr/) | 足夠對比、照顧色覺差異 [Visual design](https://developer.android.com/design/ui/xr/guides/visual-design) | 在 VST 上用大字、粗體、底色或模糊 [PICO Typesetting](https://developer.picoxr.com/document/spatial-design/layout/) | Color Alternatives [Accessibility features](https://partner.steamgames.com/doc/accessibility_features) | **≥ 7:1**（病患多為高齡）、雙重編碼（色 + 形 + 聲）〔本專案〕 |

**Steam / Valve 說明**：Steamworks 公開文件只有 runtime、輸入綁定與商店頁的 VR 欄位，沒有空間 UI 的數值規範。可引用的是商店無障礙標籤：Camera Comfort、Adjustable Difficulty、Adjustable Text Size、Color Alternatives、Playable at Your Own Pace（[Accessibility features](https://partner.steamgames.com/doc/accessibility_features)）。我們把它們當成「必須支援的功能清單」。

---

## (b) 手部互動規則

### b1. Poke（食指點按）— 以 Meta Interaction SDK 數值為準

| 參數 | 值 | 來源 |
|---|---|---|
| Hover 進入 / 離開 | 距表面 **15 cm** 進入、**20 cm** 離開（有 hysteresis 避免閃爍） | [Touch specs](https://developers.meta.com/horizon/design/touch_specs/) |
| 指尖偵測球 | 半徑 **5 mm**（食指指尖） | [Touch specs](https://developers.meta.com/horizon/design/touch_specs/) |
| 按鍵行程（poke depth） | 預設 **7 mm** | [Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/) |
| 放開判定 | 從最深點回退 **2 mm** | [Touch specs](https://developers.meta.com/horizon/design/touch_specs/) |
| Recoil assist | 按下後偵測點抬到表面上 **2 cm**，需再前進 2 cm 才算下一次 | [Touch specs](https://developers.meta.com/horizon/design/touch_specs/) |
| Touch limiting | 虛擬手停在表面，不穿透面板 | [Touch specs](https://developers.meta.com/horizon/design/touch_specs/)、[Touch BP](https://developers.meta.com/horizon/design/touch_bp/) |
| 手指限制 | 只用**食指**觸發（其他手指易誤觸、追蹤較差） | [Touch BP](https://developers.meta.com/horizon/design/touch_bp/) |

規則：
1. **本專案一律開啟 recoil assist**。中風病患常有震顫或放開慢，沒有 recoil 容易連按。〔本專案〕
2. 視覺按鈕小於最小值時，補上看不見的 hit slop，讓 hit area 達到 48 dp 以上（[Accessible VR](https://developers.meta.com/horizon/resources/design-accessible-vr/)）。
3. 常用元件放在面板**下半部**（[Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/)）。在桌面情境，就是靠近病患的那一側。
4. 元件邊角要圓：眼睛會被尖角吸引，難以停在中心（[Eyes](https://developer.apple.com/design/human-interface-guidelines/eyes)）。

### b2. Pinch / Grab

- 單一主要手勢：整個療程核心動作只用一種（grab **或** pinch），並提供提醒；辨識要寬鬆（[Hands best practices](https://developers.meta.com/horizon/design/hands-best-practices/)）。
- Pinch 要用乾淨的食指加拇指，其他手指放鬆。避免多指內捲的握法，會降低追蹤準確度（[Hands best practices](https://developers.meta.com/horizon/design/hands-best-practices/)）。
  **復健例外**：若治療目標是全掌抓握（grasp），改用「接觸式抓取」（手進入物件 collider 且手指彎曲度超過閾值即抓起），不依賴手勢辨識。這也是 Cubism 對小型不規則物件的做法（[Cubism case study](https://roadtovr.com/?p=170342)）。PICO 也建議：嚴格接觸判定要在指尖自行配置 collider（[Motion-based interaction](https://developer.picoxr.com/document/spatial-design/motion-based-interaction/)）。
- 抓取中的手可加平滑（smoothing），放開時取消，減少抖動。Cubism 依「是否持物」調整平滑（[Cubism case study](https://roadtovr.com/?p=170342)）。
- 抓取區（grab zone）可比視覺物件大，Cubism 用手時刻意放寬（同上）。〔本專案〕grab collider = 視覺尺寸 × 1.3。
- **抓物件與選 UI 的 hover 外觀、聲音要不同**（[Hands 3D](https://developers.meta.com/horizon/design/hands-3d-best-practices/)）。
- 一手即可完成所有必要操作，雙手動作要有單手替代；左右手都可用（[Android Considerations](https://developer.android.com/design/ui/xr/guides/considerations)）。

### b3. 回饋分層（hands 沒有 haptics，要用視覺 + 聲音補）

Meta 規定：每個互動元件按下時都要有視覺變化，每次成功選取都要有短而可辨識的聲音，「因為手沒有 haptics，這點最重要」（[Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/)）。PICO 也說要用視覺高亮與空間音效補觸覺（[PICO Design](https://developer.picoxr.com/document/spatial-design/)）。

| 層 | 觸發 | 視覺 | 聲音 | 依據 |
|---|---|---|---|---|
| L0 可互動提示 | 常駐 | 柔和外框或底座光暈；不閃爍 | 無 | [Eyes](https://developer.apple.com/design/human-interface-guidelines/eyes) 避免刺眼的提示 |
| L1 Hover（指尖 < 15 cm） | 接近 | **接近環**：表面出現圓環，隨距離縮小、變亮（距離即視覺） | **無**（PICO：hover 通常不給聲音） | [Touch specs](https://developers.meta.com/horizon/design/touch_specs/)、[PICO Design](https://developer.picoxr.com/document/spatial-design/) |
| L2 Contact（碰到表面） | 接觸 | 按鍵實際下沉 7 mm、顏色轉亮、**指尖發光** | 短 click（< 100 ms 長） | [Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/)、[Comfort](https://developers.meta.com/horizon/design/comfort/)（按下時往後退作為深度回饋） |
| L3 Confirm（成功） | 行程到底 / 抓起 / 放到目標 | 顏色 + 形狀改變（勾號或彈跳），小粒子 | 成功音（PICO 建議一般互動音 0.5–1.5 s） | [PICO Sound](https://developer.picoxr.com/document/spatial-design/audio/)、[Hands in VR blog](https://developers.meta.com/horizon/blog/how-hand-interactions-are-opening-new-possibilities-vr-developers/)（聲光並用） |
| L4 Task result | 一組動作完成 | 計數、星星 | 較長的獎勵音 | — |

- **一致性**：同類事件永遠同一組聲光（[Touch BP](https://developers.meta.com/horizon/design/touch_bp/)）。
- **手的染色（hand tinting）**：持物時整隻手（或指尖）染上該物件色調，放開即恢復。一眼就知道「現在抓著」。〔本專案〕
- 視覺回饋可蓋過本體感覺，讓動作「看起來對」（[Touch BP](https://developers.meta.com/horizon/design/touch_bp/)）。所以穿透要限制（touch limiting），不能讓手指穿進按鍵。
- 不閃爍、不用強烈 flash（[Hands best practices](https://developers.meta.com/horizon/design/hands-best-practices/)）。
- **延遲**〔本專案〕：L1–L3 視覺必須在偵測到事件的**同一幀**更新。聲音預先載入（Decompress On Load），在同一幀 `PlayOneShot`。72 Hz 下端到端目標 < 100 ms。不要等網路（relay/WebSocket）回應才給回饋，伺服器只記錄。

---

## (c) MR / passthrough 規則

1. **錨定到真實表面**：用語意標籤（desk/table）決定位置，並用 spatial anchor 讓物件下次出現在同一處（[MR overview](https://developers.meta.com/horizon/design/mr-overview/)）。本專案以 `TableAnchor`（MRUK 或 depth 偵測後再校正）為所有內容的父節點。
2. **物件貼平表面**：物件要與所在表面齊平（flush）（[MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/)）。〔本專案〕物件 collider 底部 = 桌面 y + 1 mm。**不允許任何物件低於桌面**：每幀檢查，若低於 `tableTop − 5 mm` 就抬回桌面並播放落定動畫。
3. **接觸陰影（contact shadow）**：用陰影讓擺放看起來真實（[MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/)）；用光影強化深度（[Comfort](https://developers.meta.com/horizon/design/comfort/)）。〔本專案〕每個桌面物件下方放一張 blob shadow quad（半徑 = 物件半徑 × 1.2，邊緣羽化，alpha 0.35–0.5），物件抬起時陰影變淡變大。這是判斷「多高、在哪」最強的線索，比真實光影便宜。
4. **遮擋（occlusion）**：Quest 3 用 Depth API 做環境遮擋（[MR overview](https://developers.meta.com/horizon/design/mr-overview/)）。scene mesh 不適合拿來做正確遮擋（[MR scene](https://developers.meta.com/horizon/design/mr-health-scene/)）。〔本專案〕真實手要能遮住虛擬物件（hand occlusion 或 hand mesh depth-only）。否則物件會「浮在手上」，深度判斷錯誤。
5. **不把虛擬物件放在真實物體後面或裡面**（[MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/)）。也不要放在病患需要互動的實體區域上（[Comfort](https://developers.meta.com/horizon/design/comfort/)），例如桌上的水杯、輔具。
6. **小物件容易遺失**，要加視覺與聲音提示（[MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/)）。掉落物要容易找回，不要逼使用者彎腰（同上）。〔本專案〕物件離開桌面邊界 > 3 cm，或掉到桌面以下：0.5 s 後淡出，在原位重生，並播放提示音。
7. **深度線索要一致**：缺少或矛盾的深度線索會造成視覺不適（[Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout)）。**文字不要加深度**（同上）。不要用填滿視野的重複紋理（[Eyes](https://developer.apple.com/design/human-interface-guidelines/eyes)）。桌面高亮用單色半透明，不要用格線鋪滿。
8. **不要過度遮蓋 passthrough**（[Immersive experiences](https://developer.apple.com/design/human-interface-guidelines/immersive-experiences)）。避免重度風格化（tint、邊緣、shader），會降低真實物體可見度（[MR scene](https://developers.meta.com/horizon/design/mr-health-scene/)）。〔本專案〕桌面覆蓋層 alpha ≤ 0.3，必須看得到真實桌面紋理。
9. **出現方式**：物件不要突然出現在很近或很大的位置，要淡入（[MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/)）。轉場要平順可預期（[Immersive experiences](https://developer.apple.com/design/human-interface-guidelines/immersive-experiences)）。
10. **不要求精細地透過 passthrough 讀小字或做精密實體動作**（[Meta passthrough](https://developers.meta.com/horizon/essentials/horizon-os-passthrough/)）。所有需要精度的目標都由虛擬物件提供清楚邊界。
11. **校正可視化**：桌面校正結果要顯示桌緣線。PICO / Meta 都提醒錯位會隨時間累積（[MR scene](https://developers.meta.com/horizon/design/mr-health-scene/)）。治療師可從 MR Control Web 觸發重新校正。

---

## (d) 坐姿桌面復健的版面規則

### d1. 參考幾何〔本專案〕

```
側視圖（單位 m，原點 = 病患雙眼正下方地面）
  眼高 ≈ 1.20（坐姿）
  桌面高 ≈ 0.75，桌近緣距眼水平 ≈ 0.20，工作區中心 ≈ 0.40，桌遠緣 ≈ 0.70
  看工作區中心的視線 ≈ 下俯 48°；看遠緣 ≈ 下俯 33°
```

- 病患做桌面任務時，**頭會自然低下**。「舒適視野」要以低頭後的視線為中心計算，不是水平視線。Android 的「中心低於視線 5°」是針對直立看面板（[Spatial UI](https://developer.android.com/design/ui/xr/guides/spatial-ui)）。我們的對應版本是：**提示與工作區中心的夾角 ≤ 20°**（PICO 垂直 ±20° 為核心區，[PICO Design](https://developer.picoxr.com/document/spatial-design/)），病患不用抬頭也能同時看到提示和手。
- **可觸及工作區**：桌近緣往內 10–45 cm、左右 ±30 cm（以軀幹中線為準）。不要求手高於心臟、過度伸展，手臂要能放回桌面休息（[Hands best practices](https://developers.meta.com/horizon/design/hands-best-practices/)）。

### d2. 指示 / HUD 放哪裡

| 位置 | 用途 | 規格〔本專案〕 | 依據 |
|---|---|---|---|
| **A. 遠緣立牌**（首選） | 任務指示、計數、倒數 | 立在桌遠緣外 2–5 cm，底邊高於桌面 3–5 cm，頂邊 < 眼高 − 25 cm；**後仰 15–25° 朝向雙眼**（只 yaw/pitch，不 roll）；寬 ≤ 50 cm，高 ≤ 18 cm；距眼 0.75–0.9 m | 錨定到桌子 [Spatial UI](https://developer.android.com/design/ui/xr/guides/spatial-ui)；面板朝向使用者、固定 roll [Hands 3D](https://developers.meta.com/horizon/design/hands-3d-best-practices/)；略低於視線 [MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/) |
| B. 近緣桌牌（次要） | 單一狀態圖示（目前手別、休息中） | 平放在桌近緣，**位於工作區外側角落**（非優勢側），傾斜 45–60° 朝向眼；**不可互動**，避免被路過的手誤觸 | 常用資訊放低處 [Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/) |
| C. 桌面上的實體式按鈕 | 病患自己要按的少數動作（開始、休息） | 放在健側手旁、工作區外 5 cm；距眼 ≤ 0.46 m；尺寸 ≥ 5°（≈ 4 cm）；3D 按鍵造型 + 7 mm 行程 | 直接觸碰 < 46 cm [Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/)；直接觸碰元素放在自然可操作的表面 [Touch BP](https://developers.meta.com/horizon/design/touch_bp/) |
| D. 物件上的標籤 | 數字、顏色名 | 貼在物件上方 4–6 cm，billboard（只繞 y 軸），隨物件移動但不隨頭 | 文字要面向使用者 [Typography](https://developer.apple.com/design/human-interface-guidelines/typography)；移動物件上的文字要少 [Visual design](https://developer.android.com/design/ui/xr/guides/visual-design) |

**禁止**：
- head-locked 或 lazy-follow 的面板擋在工作區前方。Apple：綁在頭上會讓人困住、遮蔽 passthrough（[Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout)）。Meta：不要把大內容固定在相機前（[Comfort](https://developers.meta.com/horizon/design/comfort/)）。
- 互動 UI 放在 0.5–0.8 m 中間距離（[Hands UI](https://developers.meta.com/horizon/design/hands-ui-best-practices/)）。遠緣立牌 A 因此**只顯示、不放按鈕**。
- 提示面板遮住桌面任何目標物或其陰影。〔本專案〕執行時檢查：每個目標物中心到眼睛的射線不得與面板相交。
- 同時多個面板。視窗太多會遮住環境、令人壓迫（[Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout)）；主要控制集中在一個面板（[Comfort](https://developers.meta.com/horizon/design/comfort/)）。
- 提示在周邊視野突然出現或移動（[Eyes](https://developer.apple.com/design/human-interface-guidelines/eyes)、[Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility)）。新提示要在立牌 A 原地淡入，配合一聲空間音效，音源放在立牌上。

### d3. 治療師控制與病患畫面分離

- 治療師的所有控制（難度、手別、開始/停止、校正、紀錄）**只在 MR Control Web**。協定見 `docs/mr-control-protocol.md`。
- 病患視野中**不出現**任何治療師控制、數據圖表、IP/QR（配對完成後 QR 立即隱藏）。
- 治療師遠端改設定時，病患端只看到中性狀態，例如立牌顯示「治療師正在調整…」，並暫停計時。不顯示數值變化，避免病患感覺被評分。〔本專案〕
- 參考產品：Neuro Rehab VR 由臨床人員以平板控制並管理病患體驗（[Neuro Rehab VR vs XRHealth](https://www.cbinsights.com/compare/neuro-rehab-vr-vs-xrhealth)）；XRHealth 的治療師可即時監看並調整病患的 VR 療程（[XRHealth / NeuroReality](https://www.mobihealthnews.com/news/xrhealth-acquires-cognitive-training-vr-company-neuroreality)）。我們採同樣的「雙端分工」模式。

### d4. 參考作品的版面模式（摘要）

| 作品 | 可借用的模式 | 來源 |
|---|---|---|
| First Hand（Meta 官方展示） | Interaction SDK 的 touch limiting 讓手指不穿過按鈕；開關、拉桿等實體式 UI 取代平面選單 | [Introducing First Hand](https://developers.meta.com/horizon/blog/introducing-first-hand/)、[Hands examples](https://developers.meta.com/horizon/design/hands-examples/) |
| Waltz of the Wizard | 手勢成功 = 音效 + 光爆，補 haptics | [Hands in VR blog](https://developers.meta.com/horizon/blog/how-hand-interactions-are-opening-new-possibilities-vr-developers/) |
| Maestro | 追蹤中斷時推估動作；畫面上常駐提示幫助恢復 | 同上 |
| Cubism | 精準優先：非物理「幽靈手」、接觸式抓取、持物時平滑、放寬抓取區；「招手」把遠處物件拉過來，免得伸長身體 | [Cubism case study](https://roadtovr.com/?p=170342)、[UploadVR](https://uploadvr.com/watch-cubism-hand-tracking/) |
| Table Troopers | hands-first 的 MR 桌面策略遊戲，所有內容錨在真實桌面 | [Hands examples](https://developers.meta.com/horizon/design/hands-examples/) |
| XRHealth / Neuro Rehab VR | 臨床端平板遙控；hand-tracking 遊戲請病患放下控制器 | 見 d3 |

---

## (e) 中風病患的無障礙

| 面向 | 規則 | 依據 |
|---|---|---|
| 目標尺寸 | 一般 ≥ 3°；病患模式 ≥ 5°；治療師可再放大 1.5× | Apple 60 pt [Buttons](https://developer.apple.com/design/human-interface-guidelines/buttons)；Meta 48 dp [Accessible VR](https://developers.meta.com/horizon/resources/design-accessible-vr/) |
| 對比 | 文字 ≥ 4.5:1（我們用 ≥ 7:1）；UI ≥ 3:1；**不可只用顏色**（加形狀、圖示、聲音） | [Accessible VR](https://developers.meta.com/horizon/resources/design-accessible-vr/)、[Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility) |
| 文字 | 中文 Medium 字重、句子短、每行 ≤ 15 字（PICO 上限 50 字，病患再減）；不用全大寫 | [PICO Typesetting](https://developer.picoxr.com/document/spatial-design/layout/)、[Visual design](https://developer.android.com/design/ui/xr/guides/visual-design) |
| 時間 | 不用倒數逼迫；避免自動消失的 UI；逾時可延長或關閉；不懲罰慢速或休息 | [Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility)、[Accessible VR](https://developers.meta.com/horizon/resources/design-accessible-vr/)、[Hands best practices](https://developers.meta.com/horizon/design/hands-best-practices/)；Steam「Playable at Your Own Pace」[Accessibility features](https://partner.steamgames.com/doc/accessibility_features) |
| 單手 | 所有流程單手可完成；左右手皆可；患側或健側由治療師指定 | [Android Considerations](https://developer.android.com/design/ui/xr/guides/considerations) |
| 手勢簡單 | 不用多指、雙手、複雜手勢；重複動作用最簡單手勢 | [Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility) |
| 精度 | 不要求精準指向或精準時機；可放大輸入（例如手部位移 × 2，讓半臂伸展達到全臂距離） | [Accessible VR](https://developers.meta.com/horizon/resources/design-accessible-vr/) |
| Gorilla arm | 手不高於心臟；手臂可靠回桌面；所有目標在桌面高度 ±15 cm 內；每組動作後自動休息 | [Hands best practices](https://developers.meta.com/horizon/design/hands-best-practices/)、[Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout)（直接手勢在視線高度以上很累） |
| 不需移動身體 | 坐著完成一切；物件拉近病患，而不是讓病患靠過去 | [Immersive experiences](https://developer.apple.com/design/human-interface-guidelines/immersive-experiences)、[Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout) |
| 動態 | 減少周邊動態；動畫慢而柔；無閃爍 | [Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility)、[Hands best practices](https://developers.meta.com/horizon/design/hands-best-practices/) |
| 練習 | 提供無計時的練習模式 | [MR guideline](https://developers.meta.com/horizon/design/mr-design-guideline/) |
| 難度 | 可調難度、成功門檻、反應時間 | [Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility)；Steam「Adjustable Difficulty」 |
| 單側忽略 / 視野缺損〔本專案〕 | 關鍵提示不可只出現在單側；立牌置中；空間音效引導注意力（[Immersive experiences](https://developer.apple.com/design/human-interface-guidelines/immersive-experiences)：用 Spatial Audio 引導）；治療師可設定「提示偏移到健側」 | 臨床考量 |
| 追蹤失效 | 手離開追蹤時立即凍結任務並顯示「請把手放回桌上」，不計失敗 | [Hands in VR blog](https://developers.meta.com/horizon/blog/how-hand-interactions-are-opening-new-possibilities-vr-developers/)（追蹤中斷時給提示幫助恢復） |
| 光線 | 室內使用，避免陽光直射（降低 hand tracking 準確度） | [Hands best practices](https://developers.meta.com/horizon/design/hands-best-practices/) |

---

## (f) 本專案檢查清單（MR Rehabilitation Scene）

**空間與錨定**
- [ ] 所有可見內容都是 `TableAnchor` 的子物件；場景中 0 個 head-locked 物件。
- [ ] 桌面物件底部在桌面 +1 mm；每幀防「掉到桌面下」，出界 0.5 s 內原地重生並播放提示音。
- [ ] 每個桌面物件都有 blob contact shadow，抬起時陰影變淡。
- [ ] 真實手能遮擋虛擬物件（hand / depth occlusion 開啟）。
- [ ] 桌面覆蓋層 alpha ≤ 0.3，看得到真實桌面；桌緣線清楚可見。

**版面**
- [ ] 指示面板 = 遠緣立牌：距眼 0.75–0.9 m，後仰 15–25°，與工作區中心夾角 ≤ 20°，不含任何按鈕。
- [ ] 從眼睛到每個目標物的射線不穿過任何面板（可寫成 EditMode/PlayMode 測試）。
- [ ] 病患可按的按鈕 ≤ 2 個，位於健側桌面、距眼 ≤ 0.46 m，尺寸 ≥ 4 cm，間距 ≥ 15 mm。
- [ ] 無任何互動元件落在 0.5–0.8 m。
- [ ] 病患畫面中沒有治療師控制、QR、IP、即時分數圖表。

**互動與回饋**
- [ ] Poke：食指限定、5 mm 指尖球、15/20 cm hover hysteresis、7 mm 行程、2 mm 放開、recoil 2 cm、touch limiting 全開。
- [ ] 四層回饋（接近環 → 下沉 + 亮 + 指尖光 + click → 成功聲光 → 任務總結）在**同一幀**觸發，且不等網路。
- [ ] 抓取與 UI 選取使用不同的 hover 樣式與音效；持物時手部染色。
- [ ] 所有必要流程單手可完成，左右手設定由 MR Control Web 切換。
- [ ] 追蹤遺失 → 凍結並提示，不判失敗。

**可讀性與無障礙**
- [ ] 正文字高 ≥ 1.5°，標題 ≥ 2.5°，中文 Medium；對比 ≥ 7:1；資訊不只靠顏色。
- [ ] 沒有強制倒數；有無計時練習模式；治療師可調目標尺寸倍率、速度、成功門檻。
- [ ] 手不需高於心臟；每組後自動休息；所有目標在桌面高度 ±15 cm。
- [ ] 72 Hz 以上無掉幀（在 Quest 3 上用 OVR Metrics 確認）。

**驗證**（依 AGENTS.md 的 verification ladder）
1. EditMode / PlayMode 測試：幾何規則（距離、角度、射線遮擋、物件不低於桌面）可用 `SimulatedHandSource` 自動驗證。
2. Meta XR Simulator：看回饋分層與面板角度。
3. Quest 3 實機（`scripts/deploy.sh`）：真實桌面、真實光線，最好請治療師或年長使用者試用。

---

### 參考來源索引

- Apple visionOS HIG：[Spatial layout](https://developer.apple.com/design/human-interface-guidelines/spatial-layout) · [Eyes](https://developer.apple.com/design/human-interface-guidelines/eyes) · [Gestures](https://developer.apple.com/design/human-interface-guidelines/gestures) · [Buttons](https://developer.apple.com/design/human-interface-guidelines/buttons) · [Typography](https://developer.apple.com/design/human-interface-guidelines/typography) · [Windows](https://developer.apple.com/design/human-interface-guidelines/windows) · [Materials](https://developer.apple.com/design/human-interface-guidelines/materials) · [Immersive experiences](https://developer.apple.com/design/human-interface-guidelines/immersive-experiences) · [Accessibility](https://developer.apple.com/design/human-interface-guidelines/accessibility)
- Meta Horizon OS：[Hands UI best practices](https://developers.meta.com/horizon/design/hands-ui-best-practices/) · [Touch specs](https://developers.meta.com/horizon/design/touch_specs/) · [Touch best practices](https://developers.meta.com/horizon/design/touch_bp/) · [Hands best practices](https://developers.meta.com/horizon/design/hands-best-practices/) · [Hands 3D best practices](https://developers.meta.com/horizon/design/hands-3d-best-practices/) · [Hit targets](https://developers.meta.com/horizon/design/styles_inputs_hit_targets/) · [Typography](https://developers.meta.com/horizon/design/styles_typography/) · [Comfort](https://developers.meta.com/horizon/design/comfort/) · [MR overview](https://developers.meta.com/horizon/design/mr-overview/) · [MR design guideline](https://developers.meta.com/horizon/design/mr-design-guideline/) · [MR scene](https://developers.meta.com/horizon/design/mr-health-scene/) · [Designing accessible VR](https://developers.meta.com/horizon/resources/design-accessible-vr/)
- PICO OS 6：[Spatial design](https://developer.picoxr.com/document/spatial-design/) · [Unit](https://developer.picoxr.com/document/spatial-design/unit/) · [Typesetting](https://developer.picoxr.com/document/spatial-design/layout/) · [Window](https://developer.picoxr.com/document/spatial-design/window/) · [Sound](https://developer.picoxr.com/document/spatial-design/audio/) · [Motion-based interaction](https://developer.picoxr.com/document/spatial-design/motion-based-interaction/)
- Android XR：[Spatial UI](https://developer.android.com/design/ui/xr/guides/spatial-ui) · [Visual design](https://developer.android.com/design/ui/xr/guides/visual-design) · [Considerations](https://developer.android.com/design/ui/xr/guides/considerations)
- Steam / SteamVR：[SteamVR info](https://partner.steamgames.com/doc/features/steamvr/info) · [SteamVR settings](https://partner.steamgames.com/doc/features/steamvr/settings) · [Accessibility features](https://partner.steamgames.com/doc/accessibility_features)
