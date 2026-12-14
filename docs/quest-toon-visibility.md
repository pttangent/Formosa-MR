# MR Rehabilitation Scene 的空間介面與辨識度

## 操作順序

「直接開始」先進入校準。自動掃描失敗時可改為雙手平放兩秒，核對桌面高度後才選擇訓練。已校準者可以返回分類或重新校準。治療師連線後，MR Control Web 接手操作，頭顯保留患者指示。

| 類別 | 關卡 | 辨識線索 |
| --- | --- | --- |
| 桌面動作 | 推動搬運、桌面滑動 | 圓角方框代表放置區，中空綠圈代表滑動終點 |
| 精細動作 | 操作機關、捏取組裝 | 橘色標出目前操作的零件，色環對應圓柱 |
| 空間伸手 | 自適應泡泡 | 墨色外框、亮內圈、偏心反光和緩慢變色的透明球殼 |

## 取捨與參考

- [Hand Physics Lab 開發訪談](https://developers.meta.com/vr/discover/success-stories/hand-physics-lab-holonautic/) 描述團隊如何用真手資料反覆調整互動。這裡把碰撞體和渲染模型分開，讓倒角不改變推動或放置條件。自動測試覆蓋網格外向法線和原始外框。方塊角落仍是簡化的盒形碰撞。
- [XR Games 的 BEATABLE](https://xrgames.io/games/beatable) 以敲擊真實桌面取得觸感。[報導標題中的 Aims](https://www.uploadvr.com/beatable-announcement/) 是動詞。桌面練習讓圓盤底部貼齊校準平面，選單則另以按鍵行程配合聲音。空中按鍵無法提供真實阻力。
- [Cubism 的混合實境案例](https://developers.meta.com/vr/blog/mixed-reality-mr-retention-presence-platform-tools-meta-quest-developers/) 使用簡單的彩色幾何體和手部追蹤。這裡減少場內的非操作資訊，讓實體桌面保留在中空框內。
- [Meta 的直接觸碰指引](https://developers.meta.com/vr/design/touch_usage/) 和 [Quest Surface Keyboard 操作記錄](https://www.uploadvr.com/quest-3-v85-ptc-can-turn-any-surface-into-a-virtual-keyboard/) 提供放平手掌與桌面固定的參考。使用既有的手掌取樣、食指高度微調和確認步驟。沒有取得系統鍵盤的內部演算法。
- [Quest 技能庫](https://github.com/mirzaaghazadeh/unity-meta-quest-skills) 的空間 UI、Meta Interaction SDK 和 TMP 資源清單，以及 [VR／AR 技能](https://skillsclaude.org/skills/vr-ar-2) 的深度線索和幀時間原則，作為檢查依據。直接按壓的距離按本專案坐姿操作需求設定。遠距射線選單的建議尺寸不適用於這些按鍵。

## 模型、文字、回饋

- Unity 6000.3.30f1，URP，Meta Interaction SDK 210.0.0。沿用追蹤來源，把左右食指位置交給兩個 PokeInteractor，各鍵使用固定的 ClippedPlaneSurface。手指丟失時停用對應互動器。
- 主選單比例每單位 1 mm，桌邊控制器每單位 0.7 mm。面板厚 18 單位，按鍵帽厚 16 mm，底座厚 6 單位。鍵帽朝面板移動 8 mm，選取平面上方退開 2 mm 放開。觸碰範圍使用略微內縮的矩形。
- 校準提示框底端至底座 29 mm，分類頁標題框下緣至第一排底座 41 mm，分類鍵底座間 22 mm。以實體底座為準，斜視投影和雙眼看到的間距仍會改變。
- 使用者提供的亮橘色票嵌有 LG ULTRAWIDE 色彩描述，經轉換到 sRGB 為 #FD8D33。主要鍵面使用這個亮橘色、靠近時 #FEAA66、主按鈕文字 #FFFFFF，關閉 SDF 描邊。白字和亮橘底對比有限，需在亮背景下試戴。粉圓改用 TMP 動態 SDF，取樣 90、邊距 9、圖集 2048 × 2048，保留原始字型支援新增中文。已匯入 TMP Essential Resources。動態字型首次顯示新字有額外開銷。
- 手指靠近時變亮、接觸時鍵帽下沉，到底播放原本的 50 ms 點擊音。成功擴圈 550 ms、亮點 700 ms、和弦 450 ms。泡泡使用原本 60 ms 的下滑音與噪音。音源改放獨立節點，避免把先前的光圈和影子一同移走。以上為本專案程式數值，沒有對其他遊戲做音訊頻譜量測。
- Android 的 URP renderScale 從 0.8 改為 1.3，MSAA 從無改為 4 倍，OVRManager 使用 Quality 銳化。相同基準下像素面積為原來約 2.64 倍，需測 GPU 幀時間和持續運作的溫度。無法僅憑設定判定頭顯最高可用解析度。
- 主面板統一 R16、鍵帽 R10、底座 R12。桌邊縮放只用於校準確認。正常訓練時隱藏選單、提示牌、支架和狀態牌。需要控制時，兩手掌心相對，先分開再拍手一次。控制板固定在叫出時的視線前方。可按「收起」或「繼續」隱藏，須先分開手掌再拍一次。連線訓練保留治療師操作權，只提供提示與收起。
- 手勢不使用視線或麥克風。以腕部、食指和小指近端關節的叉積推定左右掌心方向，雙掌都必須在視野內。短暫追蹤遮擋可保留先前的接近狀態，無實測合掌資料不觸發。需要雙手的手勢對單手活動受限者不一定可用，治療師可繼續透過 MR Control Web 控制。
- 保留原生 Meta OVRHand 和蒙皮。Glove.shader 使用左藍右橘底色，根據腕部平面和食指尖位置畫出奶油白袖口與指尖色塊。預覽使用 SDK 內附 OpenXRLeftHand、OpenXRRightHand 原始 FBX 的靜態姿勢，實機使用 OVRMesh 的即時網格。

## 驗證

從根目錄執行 scripts/scene.sh RehabSceneBuilder.Build 重建，接著依序執行 scripts/toon-preview.sh、scripts/validate.sh、scripts/test.sh、scripts/test.sh PlayMode。渲染需要 GPU，結果位於 Logs/ci/toon。測試含 SDK 觸發與放開、左右訓練側、兩種坐姿眼高、標題間距與模型外框。

預覽使用單眼相機及亮、暗和合成木紋桌面，固定亂數種子 33。校準文字由預覽腳本指定，控制板由模擬拍手叫出。每塊操作板另存正面及 32 度斜面圖。遮擋測試檢查選定姿勢到零件中心的視線，沒有涵蓋所有手勢及每個泡泡格位。實機需再確認強逆光下的文字、雙眼邊緣、按壓到底與回彈、追蹤中斷後恢復，以及持續訓練時的幀時間。

實作時另核對 unity-cli 的 common-workflows.md 及 Unity uGUI 2.0 隨附的 FontAssetsDynamicFonts.md、FontAssetsSDF.md、Settings.md。


## 雙手校準與高度微調

對照 2026-12-14 的兩段 Quest 錄影，第二段約 0–2 秒顯示放手提示，2–4 秒桌面浮現點陣和亮框，隨後鍵盤定位。錄影未納入版控。以下為本專案的互動設計。

- 選「手掌校準」後收起選單，在雙手前方顯示提示、進度條和百分比。手掌朝下穩定兩秒，依照取樣進度讓點陣由內向外變橘、亮起外框。失去追蹤、翻掌或移動會清空取樣。完成時顯示 100% 約半秒，再切換至側邊確認板。
- 平面中心和朝向由雙掌推算。優先採用可信的食指尖高度減 8 mm，缺少資料時以較低的手掌減 25 mm 推算。沒有深度資料時仍可操作，懸空平放也可能觸發，請核對桌面。
- 確認前，或從「選擇訓練類別 → 桌面高度」重開調整板，每次升降 2 mm，限制 ±50 mm。數字顯示相對偏移。只有自動找桌面的確認畫面允許指尖修正。手動調整、歸零、確認或離開設定後會停止修正。調整只在當次執行內保留。


## 拍手和接觸聲音

- 專案使用 Meta Interaction SDK 210。[Sequence](https://developers.meta.com/horizon/reference/unity/v65/class_oculus_interaction_pose_detection_sequence/) 組合兩個 IActiveState，專案用 OVRHand、OVRSkeleton 計算掌心方向與雙掌距離。已核對本機套件的 Sequence.cs。[JointDistanceActiveState](https://developers.meta.com/horizon/reference/unity/v71/class_oculus_interaction_pose_detection_joint_distance_active_state/) 可判斷關節距離，單一距離不足以區分拍手和靜態合掌。
- 初始參數為雙掌相對、分開至少 16 cm、合攏速度超過 0.38 m/s、掌心中心距離進入 6.8 cm 內。接近過程可容忍 85 ms 遮擋。成功後在雙掌中間顯示 0.4 秒光圈和專用提示音。選單關閉後須等 0.65 秒且再次分開才可重觸發。這些數值為本專案試用設定，需在實機檢查不同手型與速度。
- SurfaceAudio 建立八種 24 kHz 單聲道合成音、八個短音和八個可持續的空間音源。碰撞法向速度控制敲擊音量，物體大小控制音高。以接觸點的切向相對速度和質心移速區分滾動與打滑。手套以左右食指尖、掌心在物體局部座標的移動估算摩擦。音量和音高隨速度變化，離開淡出。顏色標記、光圈與路線點不發聲，泡泡沿用戳破聲。這是程序合成，未測量真實材質參數。
- 預覽指令另輸出 Logs/ci/toon/surfaces.wav。每秒依序為木質、塑膠、金屬、輕觸、滾動、滑動、布料、機械。這是乾聲樣本，遊戲中另有定位、音量和速度調變。


## 手部碰撞與雙手練習

每手使用 15 個指節膠囊、4 個從腕部延伸至指根的重疊膠囊及 1 個腕部膠囊。Meta OpenXR 和舊版 OVR 骨架使用不同的關節對照。FixedUpdate 以 MovePosition 和 MoveRotation 移動運動學剛體，使用 Continuous Speculative。重新取得追蹤時不從舊位置掃過桌面。手指彎曲仍可推物，抓取期間只忽略持物手與該物件的碰撞。單步移動限制 36 mm，快速揮動時碰撞體可能短暫落後手套。沒有修改全域碰撞矩陣或物理步長。

核對文件包括 collision-checklist.md、[choose-collision-detection-mode.html](https://docs.unity3d.com/6000.3/Documentation/Manual/choose-collision-detection-mode.html) 與 [collider-types-interaction.html](https://docs.unity3d.com/6000.3/Documentation/Manual/collider-types-interaction.html)。以專案的批次 PlayMode 測試檢查推動後的方塊位移。

布料摩擦音量上限為原始 0.115 的 −10 dB（約 0.0364），切向速度低於每秒 4.5 cm 靜音，滑動音量上限 0.08。音色測試 WAV 為未套用遊戲增益的原始樣本。

空間伸手先選訓練手，再手動調整練習區。左右位移和遠近以 5 cm 為一步，碰到邊界時截短。標準區域 62 × 32 cm，縮小為 42 × 21 cm，另加球半徑餘裕。亮框預覽以合成桌面測試。雙手按左右分色，各自計分，雙手模式的奇數目標向上取偶數。

頭顯自主雙手模式確認練習區後，將雙掌合十放在身體正前方。桌面白線會跟著兩掌的中點，穩定三秒後開始。中途放開、遺失追蹤或中點偏移超過 3 cm 需重新倒數。中線沿用桌面前後方向，測的是左右位置，沒有重新估計軀幹旋轉。若中線太靠近邊界，按「調整位置」移動亮框。單手模式和治療師直接啟動沿用所選練習區，沒有合十要求。
