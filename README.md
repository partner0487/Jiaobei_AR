<p align="center">
  <img src="Assets/Jiaobei/Icon/AppIcon.png" width="160" alt="AR擲筊 icon">
</p>

<h1 align="center">AR擲筊</h1>

<p align="center"><sub>專案名稱：Jiaobei_AR</sub></p>

<p align="center">
  用手機鏡頭在真實的地面上擲筊。<br>
  雙手捧筊、伸手、鬆手，筊杯靠真實物理落地，判斷聖筊、笑筊或陰筊。
</p>

<p align="center">
  Unity 6.3 · AR Foundation 6.3（ARCore / ARKit）· URP
</p>

---

## 畫面

| 掃描地面 | 雙手捧筊 | 伸手鬆手 |
|:---:|:---:|:---:|
| <img src="docs/images/1-scanning.png" width="220"> | <img src="docs/images/2-hold.png" width="220"> | <img src="docs/images/3-reach.png" width="220"> |
| 找到地面前，擲筊按鈕是灰的（最多約 3 秒） | 兩片平放在掌心，一正一反 | 往鏡頭正前方伸出去，放平後鬆手 |

| 聖筊 | 笑筊 | 陰筊 |
|:---:|:---:|:---:|
| <img src="docs/images/4-result-sheng.png" width="220"> | <img src="docs/images/4-result-xiao.png" width="220"> | <img src="docs/images/4-result-yin.png" width="220"> |
| 一平一凸・神明應允 | 兩面皆平・神明笑而不答 | 兩面皆凸・神明不同意 |

> 以上是 Unity Editor 的 Play 模式截圖，灰色地板是測試用的假地面。在手機上，背景會是相機拍到的真實畫面，筊杯落在 AR 偵測到的地面或桌面上。

## 怎麼玩

1. 打開 App，**鏡頭朝向地面，左右慢慢移動手機**，找到地面後「擲筊」按鈕就會亮起。開始追蹤後約 3 秒還沒找到，也會先用估計的高度讓你擲，背景繼續找。
2. **鏡頭對準地面**，心中默念要請示的問題。
3. 按下「**擲筊**」：雙手捧著筊往鏡頭正前方伸出去、放平，然後自然鬆手。
4. 筊杯落地、彈跳、停下後，畫面上方顯示結果，按「**再擲一次**」把筊收回手上。

| 結果 | 筊杯朝向 | 意義 |
|---|---|---|
| 聖筊 | 一片平面朝上、一片凸面朝上 | 神明應允 |
| 笑筊 | 兩片平面朝上 | 神明笑而不答，請再請示 |
| 陰筊 | 兩片凸面朝上 | 神明不同意 |
| 立筊 | 筊杯立起來 | 請再擲一次 |

## 特色

- **AR 落地**：
  - 同時看 AR 平面和特徵點，誰先給出穩定的高度就用誰，不用等完整的平面。
  - 找到一次就**鎖定高度**並停止偵測，已經落地的筊不會因為平面變動而跳動。
  - 約 3 秒找不到就先用估計高度（手機下方 1.2 公尺），之後找到真正的地面，下一擲自動改用。
  - 換地方，或高度看起來不對時，按「**重新定位**」重找。
  - 畫面上不顯示偵測用的白點，只有筊杯的影子。
- **貼近真實的動作**：
  - 雙手捧筊：兩片平放、凹側相對、一正一反。
  - 按下擲筊後往鏡頭正前方伸手、放平、鬆手，鬆手點一定在畫面中央。
  - 鬆手時兩片往左右分開，帶一點自然翻滾。
- **真實物理，不作弊**：
  - 結果完全由剛體物理和筊杯形狀決定，沒有任何機率加權或重心偏移。
  - 重心和轉動慣量由碰撞形狀算出來。筊杯拿在手上時是 kinematic，Unity 不會自動計算，所以程式會先暫時切成動態剛體來算。
- **落地有碰撞感**：
  - 物理材質模擬硬木，有反彈、翻滾和摩擦。
  - 每次碰撞都會發出程式合成的木頭「喀」聲，撞得越用力越響，3D 定位。
- **筊杯材質**：凸面是朱紅漆，平面是原木紋。網格和木紋貼圖都由程式產生。
- **直式手機 UI**：會避開瀏海和手勢列，結果卡有彈出動畫，手機上出結果時會震動。

## 物理與機率

筊杯是約 11 cm 長、2 cm 厚的半月形。用內建的模擬器擲 1000 次，結果如下：

| 項目 | 數值 |
|---|---|
| 聖筊 / 笑筊 / 陰筊 | 52.0% / 28.4% / 19.5% |
| 立筊 | 0.1% |
| 平均落點距離 | 0.65 m |
| 落地第一下彈起 | 約 2.5 cm |
| 每片平均彈跳 | 1.8 次 |
| 平均靜止時間 | 1.3 s |
| 落地後兩片都在畫面內 | 88.5%（手機朝下 35–65 度） |

輕輕鬆手時，笑筊會比陰筊多。這個模型的凸面比較圓，筊落地時如果立在邊上，常會順勢滾成凸面著地，也就是平面朝上。專案刻意**保留這個真實物理結果**，不調機率。如果想要更平均，比較誠實的做法是修改筊杯模型的弧度。

## 系統需求

| | 版本 |
|---|---|
| Unity | 6000.3.29f1（Unity 6.3 LTS） |
| AR Foundation / ARCore / ARKit | 6.3.5 |
| Universal Render Pipeline | 17.3.0 |
| XR Interaction Toolkit | 3.3.2 |
| Android | 最低 API 30（Android 11），ARM64，需支援 ARCore |
| iOS | iOS 15 以上，需支援 ARKit 的裝置 |

## 建置到手機

1. 用 Unity Hub 開啟專案（Unity 6000.3.29f1）。
2. 開啟場景 `Assets/Scenes/SampleScene.unity`。
3. **File → Build Profiles**，切換平台到 **Android** 或 **iOS**。
4. **Project Settings → XR Plug-in Management**，確認 Android 勾選 **ARCore**、iOS 勾選 **ARKit**。
5. **Build And Run**。
   - App 名稱：`AR擲筊`
   - Bundle ID：`com.partner0487.jiaobeiar`

在 Editor 裡也可以直接按 Play，透過 **XR Simulation** 測試。

## Editor 工具

Unity 選單列 **Jiaobei**：

| 選單 | 用途 |
|---|---|
| **Simulate Throws (500)** | 在獨立的物理場景擲 500 次，在 Console 印出各結果機率、彈跳高度、落點距離和入鏡率。不會動到目前的場景。 |
| **Setup Cup Materials** | 重新產生筊杯網格（拆成凸面、平面兩個子網格並加上 UV）、木紋貼圖和兩種材質。 |
| **Setup Floor Finder** | 建立找地面用的 FloorFinder、特徵點管理員和影子材質。 |
| **Test Floor Estimator** | 用假的特徵點測試地面高度判斷（牆面、椅子和地板同時入鏡、雜訊等 9 種情況）。 |
| **Build Android APK** | 建置測試用 APK 到 `Builds/Android/`。 |
| **Build UI** | 重新產生整套 UI（會覆蓋在場景中手動改過的 UI）。 |
| **Generate App Icon** | 用筊杯 3D 模型渲染 icon，存到 `Assets/Jiaobei/Icon/AppIcon.png`，並設為 App icon。 |

`ThrowCup` 元件右鍵選單的 **Place Cups In Hands**，可以在編輯模式預覽捧筊的位置。

## 可調參數

主要參數都在場景中 `ThrowCupsRoot` 的 **ThrowCup** 元件上：

| 區塊 | 參數 | 說明 |
|---|---|---|
| Hold | `Hold Offset`、`Hold Face Tilt`、`Flat Up Cup Index` | 捧筊的位置、掌心朝鏡頭的角度、哪一片平面朝上 |
| Reach | `Reach Distance`、`Release Height Range`、`Reach Duration` | 往前伸多遠（越近越容易落到畫面外）、鬆手高度限制、伸手時間 |
| Release | `Drop Forward Speed`、`Separation Speed`、`Tumble Spin Range` | 鬆手時順勢往前的速度、兩片分開的速度、自然翻滾的轉速 |
| Physics | `Bounciness`、`Angular Damping`、`Dynamic/Static Friction` | 彈性（每 ±0.05 約差 1 cm 彈跳高度）、旋轉阻尼、摩擦 |
| Result | `Flat Face Local Normal`、`Face Up Threshold` | 筊杯平面在模型上的方向、判定立筊的角度 |

找地面的參數在場景中的 **FloorFinder** 物件上：`Estimate After Seconds`（幾秒後改用估計高度）、`Estimated Depth`（估計高度）、`Plane / Point Stable Samples`（越大越穩、越小越快）。

改完物理參數後，建議用 **Jiaobei → Simulate Throws** 確認機率和入鏡率。

## 專案結構

```
Assets/
├── ThrowCup.cs                    # 捧筊、伸手、鬆手、物理設定、結果判定（狀態機）
├── Jiaobei/
│   ├── Scripts/
│   │   ├── JiaobeiUI.cs           # 依狀態切換按鈕、提示與結果卡
│   │   ├── FloorFinder.cs         # 找地面、鎖定高度、估計高度、影子
│   │   ├── FloorHeightEstimator.cs # 用特徵點投票算地面高度
│   │   ├── CupImpactSound.cs      # 程式合成的木頭碰撞聲
│   │   └── SafeAreaFitter.cs      # 避開瀏海與手勢列
│   ├── Materials/                 # CupLacquer（朱紅漆）、CupWood（原木）
│   ├── Meshes/JiaobeiCup.asset    # 拆成凸面 / 平面兩個子網格、加上 UV 的筊杯
│   ├── Textures/WoodGrain.png     # 程式產生的木紋
│   ├── UI/                        # 圓形、圓角矩形、外框 sprite
│   └── Icon/AppIcon.png
├── Editor/
│   ├── JiaobeiThrowSimulator.cs   # 擲筊統計模擬器
│   ├── JiaobeiSetup.cs            # 產生材質與 UI
│   └── JiaobeiIconMaker.cs        # 產生 App icon
├── ComplexColliders/              # V-HACD 產生的筊杯凸包碰撞體
├── Scenes/SampleScene.unity       # 主場景
└── 擲筊.fbx                        # 筊杯模型
docs/images/                       # README 截圖
```

## 已知限制

- 使用估計高度時，如果和實際高度差很多，移動手機會覺得筊杯有點浮或滑動。
- 鎖定後只認一個高度，從地板換到桌面要按「重新定位」。
- 第二片筊（擲筊2）用的是 Medium 精度的碰撞體，靜止時偶爾會停在稍微傾斜的角度，但不影響判定。
- 鏡頭太平（朝下不到 35 度）時，落地後的筊杯可能跑到畫面下緣外。

## 致謝

- [Unity AR Mobile 範本](https://unity.com/)：XR Origin、AR 平面視覺化與部分 UI 素材
- [思源黑體 Source Han Sans TC](https://github.com/adobe-fonts/source-han-sans)：中文字型（SIL Open Font License）
- [V-HACD for Unity](https://github.com/rorygames/VHACD)：產生筊杯凸包碰撞體

## 授權

版權所有 © 2026 partner0487，**保留所有權利**。

原始碼公開供閱讀。未經書面同意，不得複製、修改、散布本專案，也不得以本專案為基礎製作或上架應用程式（包括 Google Play、App Store）。第三方素材（Unity 範本與套件、思源黑體、Inter 字型、V-HACD）依其各自的授權使用。完整條款請見 [LICENSE](LICENSE)。
