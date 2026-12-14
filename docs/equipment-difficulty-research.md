# 上肢職能治療桌上器材：難度分級研究與 VR 物理沙盒參數建議

> 目的：為 MR Rehabilitation Scene 的物理器材沙盒提供「可調難度參數」的臨床依據與 VR 轉譯方式。
> 範圍：攀爬架（肩梯）、垂直套圈塔、手搖臂力機、推拉滑板／砂磨板、前臂旋轉器、桌上轉盤、彈簧按鈕板。
> 研究日期：2026-12。標註「(業界常見)」者為器材常規或治療慣例，未找到正式出版數值；標註「(建議)」者為本專案依臨床原則推導的預設值，需由治療師驗證。

---

## 0. 通用原則

### 0.1 職能治療的「分級」(grading) 是什麼
- 分級 = 逐步調整活動的身體、認知、心理需求以達成治療目標；病人能完成時「升級」，太困難時「降級」。[Akter, Grading Activity](https://www.slideshare.net/ShamimaAkter4/grading-activity-in-occupational-therapy)
- 肌力向度：調整**速度**與**阻力**；耐力向度：調整**持續時間**、**頻率**、使用肌群、強度。（同上）
- Framework of Occupational Gradation (FOG)：以「主動動作的自由度」系統化挑戰上肢功能，並可調整人、任務／物件屬性與環境。[Stockman](https://independent.academia.edu/GailStockman)
- 分級階梯要事先決定「幾級」與「多久升一級」，且不應加重疲勞。[Sheffield Hallam, activity grading](https://sites.google.com/my.shu.ac.uk/fatigue-management/interventions/activity-grading)

### 0.2 VR 沒有力回饋時，「阻力」如何轉譯
真實器材靠重量／摩擦／彈簧產生的「力量需求」，在手部追蹤 VR 中無法直接施加。可轉譯為下列可量測的**動作需求**：

| 真實參數 | VR 轉譯 | 為何有效 |
|---|---|---|
| 阻力／重量 | 物件**跟隨延遲**（高阻尼的速度上限、spring-damper 拉動），需**持續**施力方向的動作才能移動 | 把「用力」轉成「持續、穩定、慢速的動作控制」 |
| 摩擦 | 位移需超過**死區**（靜摩擦閾值）才開始動；放手立即停止（動摩擦） | 要求主動起始與持續推進 |
| 握力 | **抓握嚴格度**：需多少指節屈曲角度／幾根手指包覆才算握住；鬆手閾值 | 以「握得夠緊」取代「握得夠大力」 |
| 精準度 | 目標**容差**縮小、**不吸附**（no snap）、需對準角度 | 符合 Fitts 定律的難度指數 |
| 穩定度 | 到位後**停留時間**（hold）；抖動超過閾值則重新計時 | 訓練等長控制與末端穩定 |
| 關節活動度 | 目標放在更高／更遠／更大角度；以頭盔座標與病人肩高、臂長**個人化** | 直接要求 ROM |
| 重量感 | 擬真視覺：手被「拖住」的幽靈手、物件晃動、聲音／觸覺（控制器不可用時以音效） | 偽觸覺 (pseudo-haptics) |

### 0.3 適應性難度 (Adaptive Difficulty)
- **Challenge Point Framework**（Guadagnoli & Lee, 2004）：最佳學習發生在「功能性任務難度」相對個人技能剛好的點；技能進步後挑戰點會移動，需持續調整。中等難度通常優於太易或太難。[Wikipedia](https://en.wikipedia.org/wiki/Challenge_point_framework)；[2025 scoping review (Leeds Beckett)](https://eprints.leedsbeckett.ac.uk/id/eprint/12281/1/ChallengeAcceptedASystematicScopingReviewOfTheapplicationsOfTheChallengePointFrameworkPV-JONES.pdf)
- **成功率帶控制**：VVITA 試驗在成功率 70–90% 時維持難度，高於則升級、低於則降級。[NCT07103122](https://clinicaltrials.gov/study/NCT07103122)
- **Fitts 定律定義難度**＋依進展自動調整（機器人疊杯任務）。[par.nsf.gov](https://par.nsf.gov/servlets/purl/10582325)
- **閉環難度適應**（外骨骼輔助 VR 伸手抓握）。[PMC5108796](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC5108796/)
- **運動學適應**：依動作品質調難度，兼顧挑戰與疲勞。[Essex, Standalone Immersive VR](https://repository.essex.ac.uk/44174/1/A_Standalone_Immersive_VR_System_for_Upper_Limb_Stroke_Rehabilitation.pdf)
- 以**每分鐘重複次數**量化 VR 上肢運動強度，並與難度連動。[PubMed 32421460](https://pubmed.ncbi.nlm.nih.gov/32421460/)

**本專案建議演算法 (建議)**：每 5–10 次嘗試為一個窗口；成功率 >90% 且平均完成時間低於基準 → 升一級（一次只調**一個**參數）；<70% 或出現代償（軀幹前傾 >15 cm、聳肩）→ 降一級；治療師可在 MR Control Web 鎖定任一參數。

### 0.4 共通關節活動度參考
- 肩屈曲：10 項 ADL 平均需 **121° ± 7°**（Namdari 2012）。[Drexel](https://researchdiscovery.drexel.edu/esploro/outputs/journalArticle/Defining-functional-shoulder-range-of-motion/991019276220704721)；另一研究：完成所有測試活動需肱骨上舉 **0–108°**。[PMC4049033](https://pmc.ncbi.nlm.nih.gov/articles/PMC4049033)
- 前臂旋轉：正常各約 **80–90°**（合計 ~160–180°）；功能弧 **50° 旋前 + 50° 旋後**（Morrey/Kapandji），現代任務可能需 **65° 旋前 / 75° 旋後**。[Thieme](https://www.thieme-connect.de/products/ejournals/abstract/10.1055/s-0035-1545648)；[Roderic UV](https://roderic.uv.es/bitstreams/cfb64cea-e195-425f-80da-b84b5cca2b4e/download)
- 旋前在肘伸直時最大，旋後在肘屈曲時最大 → 肘角度本身是難度參數。（同上）

---

## 1. 攀爬架／肩梯（Climbing Frame，抬橫桿到更高橫檔）

主要目標：肩屈曲／外展、伸手、抗重力上舉、雙側協調。

| 參數 | 臨床意義 | 建議範圍（簡單 / 中等 / 困難） | VR 實作方式 |
|---|---|---|---|
| 最高目標橫檔高度 | 決定肩屈曲角度需求 | 肩峰下 10 cm（~70°）/ 肩高（~90°）/ 肩上 25 cm（~120–140°）(建議，依 Namdari 121°) | 以頭盔估計肩高與臂長，目標高度換算成肩屈曲角度，不用絕對公分 |
| 橫檔間距 | 每次上移的幅度 | 8 / 5 / 3 cm (業界常見器材 3–8 cm) | 間距小＝需更精準對位；搭配容差 |
| 前後距離（伸手距離） | 肩屈曲＋肘伸直需求 | 臂長 60% / 75% / 90% | 架子相對病人座位的距離參數 |
| 橫桿重量 | 抗重力肌力 | 輕 / 中 / 重（VR：0.15 / 0.35 / 0.6 s 跟隨時間常數） | 高阻尼：桿子以 spring-damper 追手，上移速度上限 0.5 / 0.3 / 0.15 m/s |
| 單側 vs 雙側 | 雙側對稱 vs 患側獨立 | 雙手抬 / 雙手但患側須主導 / 單手（患側） | 雙手模式要求兩手高度差 <5 cm 才能移動 |
| 抓握型態 | 粗握 vs 捏握 | 掌握粗桿（Ø35 mm）/ 標準（Ø25 mm）/ 捏握細桿或小木栓（Ø12 mm） | 抓握判定：需 ≥3 / ≥4 指包覆，或拇指-食指捏握 |
| 放置容差 | 精準度 | ±3 cm / ±1.5 cm / ±0.8 cm，無吸附 | 困難級不 snap，桿需兩端皆落入槽內且角度 <10° |
| 停留時間 | 末端穩定 | 0 / 1 / 3 s | 放置前在目標上方穩定停留 |
| 重複次數 | 耐力 | 5 / 10 / 15 次 | 治療師設定 |

## 2. 垂直套圈塔／圈圈樹（Ring Tower / Cone Tree）

主要目標：伸手到不同高度與方位、跨中線、抓放控制、手眼協調。

| 參數 | 臨床意義 | 建議範圍（簡單 / 中等 / 困難） | VR 實作方式 |
|---|---|---|---|
| 柱高／放置高度 | 肩屈曲需求 | 桌面 +15 cm / 肩高 / 肩上 20 cm | 依肩高換算 |
| 柱間水平距離與方位 | 伸手距離、跨中線、外展 | 同側 30 cm / 中線 45 cm / 跨中線至對側 60° | 柱位置以病人為中心的極座標設定 |
| 圈內徑 vs 柱徑間隙 | 對準精度 | 間隙 15 / 8 / 3 mm | 真實碰撞，不吸附；困難級需垂直插入（傾角 <15°） |
| 圈外徑／厚度 | 抓握型態 | 大圈 Ø12 cm 粗握 / Ø8 cm / Ø5 cm 薄圈捏握 | 抓握嚴格度隨尺寸切換 |
| 圈「重量」 | 抗重力 | 輕 / 中 / 重 | 跟隨阻尼，同上 |
| 柱的傾角 | 前臂旋轉＋手腕需求 | 垂直 / 傾 30° / 水平 | 傾斜柱需旋前旋後才能套入 |
| 移動距離（起點→終點） | 動作幅度 | 20 / 40 / 60 cm | |
| 停留／完成時限 | 速度 | 無時限 / 8 s / 4 s 每圈 | 可選，避免太早加入 |
| 雙手 | 雙側協調 | — / 一手傳遞給另一手 / 雙手同時各套一圈 | |

## 3. 手搖臂力機（Arm / Upper-Body Ergometer）

主要目標：心肺耐力、肩肘交替屈伸、雙側節律協調。

| 參數 | 臨床意義 | 建議範圍（簡單 / 中等 / 困難） | VR 實作方式 |
|---|---|---|---|
| 負荷（W） | 強度 | 0–10 W / 10–20 W / 20–30 W+ | 曲柄角速度阻尼：τ = c·ω；以「維持目標轉速所需的持續手部切向速度」呈現 |
| 轉速（rpm） | 節律、動作速度 | 20–30 / 30–45 / 45–60 rpm | 目標轉速帶（±5 rpm），以節拍器／音效提示 |
| 時長 | 耐力 | 2 / 5 / 10 分鐘（可分段） | |
| 曲柄半徑 | 肩肘 ROM | 10 / 15 / 20 cm | 直接改變手部圓周 |
| 曲柄軸高度 | 肩屈曲角度 | 胸口下方 / 胸口 / 肩高 | |
| 同步 vs 交替 | 雙側協調模式 | 單側 / 雙側同相 / 雙側反相（180°） | 判定兩手相位差 |
| 握把 | 抓握 | 粗握把可綁手 / 粗握 / 細握或要求持續握緊 | 放手即停 |
| 方向 | 不同肌群 | 前轉 / 前後交替 / 每 30 s 反轉 | |

臨床數據：偏癱中風受試者在 10 W 下自選轉速僅 **37 ± 7 rpm**，部分人無法維持 50 rpm；測試從 10 W 開始、每分鐘 +5 或 +10 W。[Oyake 2017, PMC5804117](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC5804117/)。中風後雙側最快約 **64 ± 39 rpm**，分級運動約 54 rpm（對照組 104–141 rpm）。[PMC4926010](https://pmc.ncbi.nlm.nih.gov/articles/PMC4926010)。三週、每週 5 天的手臂踩車訓練可改善痙攣與控制。[PubMed 17241642](https://api-pubmed-ncbi.laibokeji.com/17241642)。上肢踩車的分級測試每 2 分鐘加負荷。[Mayo Clinic](https://www.mayoclinic.org/medical-professionals/news/arm-ergometer-provides-alternative-to-conventional-stress-testing/mac-20429419)

**VR 注意**：VR 無法量測瓦特；以「轉速 × 阻尼係數」作為虛擬功率指標，僅供相對進展，不可對外宣稱等同真實瓦特。

## 4. 推拉滑板／砂磨板／雙側滑行器（Push-Pull Slider / Sanding Board）

主要目標：肩屈伸＋肘伸直、軀幹穩定下的前伸、雙側協調、抑制屈肌協同。

| 參數 | 臨床意義 | 建議範圍（簡單 / 中等 / 困難） | VR 實作方式 |
|---|---|---|---|
| 摩擦／阻力 | 肌力 | 低 / 中 / 高 | 靜摩擦死區 0.5 / 1.5 / 3 cm；滑行速度上限 0.6 / 0.35 / 0.2 m/s |
| 斜度 | 抗重力（向上推更難） | 0° / 10° / 20° | Reha-Slide Duo 最高可傾 20°，且兩把手摩擦可分別調整。[Bilateral Sander](https://pisceshealth.com/bilateral-sander) |
| 行程 | 前伸 ROM | 臂長 40% / 60% / 80% | 目標線位置 |
| 路徑 | 動作複雜度 | 直線前後 / 斜線 / 8 字形或圓形軌跡 | 軌跡偏差容差 5 / 3 / 1.5 cm |
| 雙手 vs 單手 | 雙側訓練 | 兩把手連動 / 兩把手獨立但需同步 / 單患側 | 兩手各自摩擦（患側較低或較高） |
| 把手 | 抓握 | 平掌壓（不需握）/ 直立粗握 / 握緊才移動 | 平掌模式只需手掌接觸＋下壓 |
| 重複／節奏 | 耐力 | 10 / 20 / 30 次，或節拍 | |

雙側訓練證據：部分回顧支持雙側上肢訓練，其他認為與其他治療相當。[StrokEngine](https://www.strokengine.ca/intervention/bilateral-arm-training/)

## 5. 前臂旋前／旋後器（Forearm Rotator）

主要目標：前臂旋轉 ROM、旋轉肌力、門把／湯匙等 ADL。

| 參數 | 臨床意義 | 建議範圍（簡單 / 中等 / 困難） | VR 實作方式 |
|---|---|---|---|
| 目標旋轉角度（每向） | ROM | ±30° / ±50° / ±75–85° | 以手腕骨架相對前臂的滾轉角量測；功能弧 50/50°，現代任務 65/75° |
| 旋轉阻力 | 肌力 | 低 / 中 / 高 | 旋鈕角速度上限 180 / 90 / 45 °/s；或阻尼使把手落後手部旋轉 |
| 肘角度 | 改變可用 ROM 與代償 | 肘屈 90° 靠桌 / 肘屈 90° 不支撐 / 肘伸直 | 偵測肩外展代償（上臂離身 >20° 則不計） |
| 把手直徑／形狀 | 握力需求 | Ø40 mm 粗握 / Ø30 mm / 鑰匙型捏握 | 抓握嚴格度 |
| 末端停留 | 末端控制 | 0 / 1 / 2 s | |
| 節奏 | 速度控制 | 自選 / 30 次/分 / 60 次/分 | |
| 重複 | 耐力 | 10 / 20 / 30 | |

依據：正常 ROM 與功能弧見 §0.4。研究用等長扭力裝置於 60° 旋後、30° 旋後、中立、30° 旋前、60° 旋前測量。[AJOT 2023](https://sage.cnpereading.com/doi/10.5014/ajot.2023.050238)。商用器材以更換彈性／阻力等級（顏色）或調整手的位置分級。[CanDo wheel](https://www.vitalitymedical.com/cando-pronation-supination-wrist-exercise-wheel.html)；[Power-Web](https://www.walmart.com/ip/28596726)。治療中常見的前臂旋轉靈巧度練習。[Sydney eSkills](https://physio-eskills-medicine-and-health.sydney.edu.au/neurological-dexterity-forearm-sup-pron-u11/)

## 6. 桌上轉盤／旋轉臂運動器（Table Wheel / Rotary Arm Exerciser）

主要目標：肩水平內收外展＋肘屈伸的多關節協調、圓周動作平順度。

| 參數 | 臨床意義 | 建議範圍（簡單 / 中等 / 困難） | VR 實作方式 |
|---|---|---|---|
| 盤半徑（握把離軸） | 動作幅度 | 10 / 20 / 30 cm | |
| 轉盤平面 | 抗重力程度 | 水平（桌面）/ 傾斜 45° / 垂直（牆面） | 垂直面上半圈需肩屈曲 |
| 阻尼 | 肌力 | 低 / 中 / 高 | 角加速度受限；鬆手立即減速（高摩擦） |
| 方向 | 不同肌群 | 順時針 / 交替 / 指定象限來回 | |
| 圈數或時間 | 耐力 | 10 圈 / 20 圈 / 2 分鐘 | |
| 轉速 | 速度控制 | 自選 / 10–15 rpm / 20 rpm 帶 | |
| 平順度 | 動作品質 | 不判 / 速度變異 <40% / <20% | 以握把切向速度變異係數評分 |
| 握把 | 抓握 | 粗把手 / 標準 / 指尖小球 | |

（無找到專屬出版數值；範圍為依前述 ergometer 與 ROM 資料推導 (建議)）

## 7. 站立桌／彈簧按鈕板（Push-Button Board）

主要目標：伸手定位、肘伸直下壓、反應速度、視覺掃描；站立時並訓練姿勢控制。

| 參數 | 臨床意義 | 建議範圍（簡單 / 中等 / 困難） | VR 實作方式 |
|---|---|---|---|
| 按鈕直徑 | 精準度（Fitts） | 8 / 5 / 3 cm | 真實碰撞，按壓面需位於按鈕內 |
| 按壓行程與彈簧力 | 肌力、指／掌按壓 | 行程 1 / 2 / 3 cm | VR：需手指／手掌持續下壓至底部（行程）並停留 0 / 0.3 / 0.8 s；速度過快不算 |
| 按壓部位 | 手指分離 | 手掌 / 食指 / 指定手指（其他手指需伸直） | 以骨架判定哪根指尖觸發 |
| 按鈕分布範圍 | 伸手 ROM、跨中線 | 中央 40 cm 寬 / 70 cm / 全臂展＋高處 | 依臂長個人化 |
| 亮燈時限 | 反應速度 | 無限 / 3 s / 1.2 s | |
| 序列複雜度 | 認知負荷 | 單一亮燈 / 二選一（顏色規則）/ 序列記憶 | |
| 板面角度與高度 | 抗重力 | 水平桌面 / 傾 45° / 垂直面至肩高 | |
| 姿勢 | 平衡 | 坐 / 站立扶桌 / 站立單手 | 偵測頭盔高度判斷 |
| 數量 | 耐力 | 20 / 40 / 60 次 | |

（按鈕板無找到出版分級數值；上表為治療慣例與 Fitts 原則推導 (建議)）

---

## 8. 實作建議（給沙盒）

1. **參數物件化**：每件器材一個 `DifficultyProfile`（ScriptableObject 或序列化 JSON），欄位如：`targetHeightShoulderRatio`、`reachArmRatio`、`followDamping`、`staticFrictionDeadZone`、`maxSpeed`、`placementTolerance`、`snapEnabled`（困難級 false）、`holdTime`、`graspStrictness`（minCurledFingers, requirePinch）、`bilateralMode`、`reps`、`timeLimit`。
2. **個人化基準**：校準時量測肩高、臂長、最大舒適伸手與前臂最大旋轉角；所有距離／角度以比例表示，避免絕對公分。
3. **一次只調一個軸**：升降級時依序調 ROM → 精準度 → 阻尼 → 速度 → 耐力，便於治療師解讀。
4. **代償偵測**：軀幹前傾（頭盔前移 >15 cm）、聳肩（頭盔下降相對於肩）、上臂外展代償旋前 → 該次不計並提示。
5. **誠實標示**：VR 無真實負荷，報表用「虛擬阻力等級」而非 W / N·m。
6. **成功率帶 70–90%** 作為自動適應預設，治療師可在 MR Control Web 關閉自動適應或鎖定參數。

## 參考來源
- Activity grading：https://www.slideshare.net/ShamimaAkter4/grading-activity-in-occupational-therapy ；https://sites.google.com/my.shu.ac.uk/fatigue-management/interventions/activity-grading ；https://independent.academia.edu/GailStockman
- Challenge point：https://en.wikipedia.org/wiki/Challenge_point_framework ；https://eprints.leedsbeckett.ac.uk/id/eprint/12281/1/ChallengeAcceptedASystematicScopingReviewOfTheapplicationsOfTheChallengePointFrameworkPV-JONES.pdf
- VR 適應：https://clinicaltrials.gov/study/NCT07103122 ；https://par.nsf.gov/servlets/purl/10582325 ；https://www.ncbi.nlm.nih.gov/pmc/articles/PMC5108796/ ；https://repository.essex.ac.uk/44174/1/A_Standalone_Immersive_VR_System_for_Upper_Limb_Stroke_Rehabilitation.pdf ；https://pubmed.ncbi.nlm.nih.gov/32421460/
- 肩 ROM：https://researchdiscovery.drexel.edu/esploro/outputs/journalArticle/Defining-functional-shoulder-range-of-motion/991019276220704721 ；https://pmc.ncbi.nlm.nih.gov/articles/PMC4049033
- 前臂 ROM／旋轉器：https://www.thieme-connect.de/products/ejournals/abstract/10.1055/s-0035-1545648 ；https://roderic.uv.es/bitstreams/cfb64cea-e195-425f-80da-b84b5cca2b4e/download ；https://sage.cnpereading.com/doi/10.5014/ajot.2023.050238 ；https://www.vitalitymedical.com/cando-pronation-supination-wrist-exercise-wheel.html
- Ergometer：https://www.ncbi.nlm.nih.gov/pmc/articles/PMC5804117/ ；https://pmc.ncbi.nlm.nih.gov/articles/PMC4926010 ；https://api-pubmed-ncbi.laibokeji.com/17241642 ；https://www.mayoclinic.org/medical-professionals/news/arm-ergometer-provides-alternative-to-conventional-stress-testing/mac-20429419
- 雙側滑板：https://pisceshealth.com/bilateral-sander ；https://www.strokengine.ca/intervention/bilateral-arm-training/
