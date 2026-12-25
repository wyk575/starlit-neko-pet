# 星夜猫耳 (Starlit Neko)

![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20%7C%20Antigravity-9b7bff)
![Runtime](https://img.shields.io/badge/.NET-10.0%20WPF-634ae8)
![License](https://img.shields.io/badge/Code%20License-MIT-6ee7c8)
![Assets](https://img.shields.io/badge/Assets-CC%20BY--NC--SA%204.0-ff7aa8)

灵感源自星夜猫耳少女插画的开源二次元陪伴全家桶：**Windows 原生可互动 Q 版桌宠** + **Antigravity 深浅双套星空皮肤插件**。

- **零 NuGet 外部依赖**，纯原生 `.NET 10 WPF` + 透明穿透置顶小窗，轻巧丝滑。
- **声画同步**：内置 **56 句软萌中文猫娘语音 + 12 种水晶星光与趣味音效**，猫猫嘴里说的与头顶星夜磨砂气泡 100% 同步。
- **双手扒边框探头**：把猫猫拖到屏幕最左或最右边缘，她会双手扒住边框微斜偷看你，点一下才滑出来打招呼！

---

## 效果预览

### 1. 桌宠全套 11+1 精抠透明动作
![Starlit Neko Sprites Showcase](docs/sprites-showcase.png)

### 2. 专属「双手扒屏幕边框」微斜探头效果
![Starlit Neko Edge Peek Showcase](docs/peek-showcase.png)

### 3. Antigravity「星夜猫耳」深浅双套皮肤
| 星夜深色首页 | 月光浅色首页 |
| :---: | :---: |
| ![Home Dark](docs/theme-home-dark.webp) | ![Home Light](docs/theme-home-light.webp) |

| 右下角猫猫陪伴聊天背景 |
| :---: |
| ![Chat Dark](docs/theme-chat-dark.webp) |

---

## 核心特性

### Windows 独立互动桌宠 (`src/StarlitNekoPet`)
- **16 套精抠透明立绘**：元气待机、自然眨眼帧、开心跳跃、害羞脸红、蜷缩打盹（头身比例已统一对齐）、拎起悬空、Wink 比心飞吻、捧星光鲷鱼烧啃啃、伸懒腰打哈欠、戳下巴歪头好奇、挥手迈小碎步、元气冲刺跑、摔倒揉脑袋、开心转圈舞、叉腰鼓嘴傲娇、以及专属双手扒边框探头图。
- **物理与自然动态**：
  - 60fps 阻尼弹簧压扁回弹、真实重力抛物线二连跳、2.5D 原地 360° 转圈；
  - 每 3~5 秒自然眨眼（带俏皮连眨两下）；
  - 可开关的**沿任务栏自主迈小碎步散步**与静音日常小动作（伸懒腰、偷啃鱼干、歪头张望）。
- **互动玩法一览**：

| 操作 | 效果 |
| :--- | :--- |
| 左键单击猫猫 | 随机触发不重复活泼动作（二连跳 / 害羞扭捏 / 转圈飞吻 / 挥手 / 歪头 / 开心转圈舞 / 叉腰鼓嘴傲娇），同步播放猫娘语音 + 风铃 + 爱心星光粒子 |
| 2.2 秒内连摸 5 下 | 触发超级连击彩蛋：彩虹星星雨 + 转圈高跳 + 暴击撒娇语音 |
| 按住拖动 | 切换“被拎起”萌姿并带物理阻尼钟摆摇晃 |
| 贴到屏幕最左 / 右边缘松手 | 自动吸附扒住边框、只露上半身微微斜着偷看；悬停只会悄悄多探 6px，**左键点击才滑出打招呼**，移开 4 秒后缩回 |
| 右键猫猫 / 系统托盘 | **星夜风设置面板**（羁绊好感度卡片 + 声音开关 + 0~100 自由音量滑动试听 + 30%~150% 实时体型缩放 + 开机自启 + 整点报时与久坐/深夜提醒 + 手动检查更新）、**抛一颗小星星**追逐玩具、投喂星光小鱼干、比心、听情话、16 套动作展示（含哄睡觉与摔倒揉脑袋）、贴边探头、开关自动散步/边缘吸附/置顶/音效、编辑情话词库 |

- **星夜风可视化设置面板**：右键或系统托盘打开「设置面板」，支持星夜羁绊好感度卡片、声音总开关、`0~100` 自由滑动音量与试听、`30%~150%` 实时无级缩放体型（默认 `100%` = `210px` 标准尺寸，底边锚定且边缘吸附判定自动按比例适配）、用户级开机自启开关（写入 `HKCU\...\Run`），以及各项互动偏好开关实时双向同步。
- **陪伴与互动小玩意**：
  - **好感度与小鱼干养成**：6 阶星夜称号（Lv.1 初见星光 → Lv.6 永恒星河羁绊），完全保存在本地 `%LOCALAPPDATA%`；升级解锁彩虹星雨庆祝、更丰富的星光粒子以及高好感专属情话。
  - **抛小星星追逐玩具 & 摔倒彩蛋**：一键抛出全鼠标穿透、带重力弹跳与旋转光晕的小星星，猫猫会切换多姿势奔跑（扬起星尘）去扑住并向你邀功；中途有低概率（18%）触发可爱摔倒揉脑袋彩蛋，配搞笑扑通音效和不气馁语音，爬起来继续冲！
  - **整点报时 & 久坐喝水 / 深夜催睡提醒**：支持独立开关及 `30/45/60/90` 分钟提醒间隔，到点开口语音提醒，深夜 `23:30~04:00` 自动切换软萌催睡模式。
- **自定义私人台词与配置隔离**：默认台词随程序发布（`quotes.json`），个人偏好与私人台词自动保存在 `%LOCALAPPDATA%\StarlitNekoPet\`（`settings.json` 与 `quotes.local.json`），右键点击「编辑私人台词」会自动创建本地副本，不污染程序目录、保存即热生效。如需纯绿色便携模式，可在 `.exe` 同级目录新建一个名为 `portable.mode` 的空文件。

### Antigravity 主题皮肤 (`antigravity-theme/starlit-neko`)
- 深浅双套预设（同组名 `星夜猫耳`）：深空靛蓝星夜配色 + 月光淡紫白护眼配色 + 定制星空语法高亮。
- 16:9 宽屏首页壁纸 + 右下角探头猫猫聊天背景，全平台（Windows / macOS / Linux）通用。

---

## 快速使用

### 方式一：普通用户直接下载（免安装 .NET / Python）
前往本仓库 **Releases** 页面下载 `StarlitNeko-Portable-win-x64.zip`，完整解压后：
- **启动桌宠**：双击 `星夜猫耳桌宠\StarlitNekoPet.exe` 即可直接运行（Windows 10 / 11 64 位通用）。
- **安装皮肤**：双击 `Antigravity皮肤插件\一键安装皮肤到Antigravity.bat`，然后打开 Antigravity 到插件页或 **Settings > Appearance > Preset** 选择「星夜猫耳」点击 **Apply**。

### 方式二：手动安装 Antigravity 皮肤（全平台）
将仓库中的 `antigravity-theme/starlit-neko` 文件夹复制到：
- **Windows**：`%USERPROFILE%\.gemini\config\plugins\starlit-neko\`
- **macOS / Linux**：`~/.gemini/config/plugins/starlit-neko/`

重启或刷新 Antigravity 后，在 **Settings > Appearance > Preset** 中启用「星夜猫耳」。

### 方式三：开发者从源码编译与打包
环境要求：Windows 10/11 + [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。

```powershell
# 编译并运行
dotnet run --project src/StarlitNekoPet/StarlitNekoPet.csproj -c Release

# 发布免环境单文件绿色版
dotnet publish src/StarlitNekoPet/StarlitNekoPet.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none -p:DebugSymbols=false `
  -o dist/StarlitNekoPet
```

---

## 仓库目录与工具

```text
├── src/StarlitNekoPet/       # .NET 10 WPF 桌宠源码、16 张透明立绘、68 个音效及词库
├── antigravity-theme/        # Antigravity「星夜猫耳」双套皮肤插件与 Windows 一键安装脚本
├── tools/
│   ├── SpriteProcessor/      # 离线 C# 绿幕 Flood-Fill + Despill 抠图与比例对齐/质检工具
│   ├── generate_sounds.py    # 合成水晶星光风铃 + edge-tts 批量生成语音与字幕索引脚本
│   └── pre_release_check.py  # 发布前隐私、密钥、媒体元数据与发布包自动安检脚本
├── docs/                     # README 展示预览图
└── .github/workflows/        # Push v* 标签自动打包并发布 Release 的 GitHub Actions
```

---

## 🔒 隐私说明 / Privacy

星夜猫猫桌宠采用本地运行模式，重视用户隐私。

- 无需注册或登录账号。
- 桌宠核心功能无需联网即可使用。
- 仅当用户主动点击「检查更新」时，程序才会向 GitHub Releases 公开只读接口查询最新版本号，不上传任何设备或个人信息。
- 不收集或上传用户个人信息。
- 不包含广告、用户行为统计或遥测服务。
- 用户偏好设置及自定义台词仅保存在本地（默认位于 `%LOCALAPPDATA%\StarlitNekoPet\`）。
- 不读取或上传用户的剪贴板内容。

用户可以通过删除本地配置文件清除个人设置。

本项目的源代码公开，欢迎检查和监督。

---

## 开源协议与声明

- **代码与配置脚本**：采用 [MIT License](LICENSE) 开源。
- **美术与语音素材**：仓库内的角色立绘、壁纸、合成语音及音效素材为 AI 辅助创作生成，采用 **CC BY-NC-SA 4.0** 协议共享，仅供个人学习、欣赏与非商业交流，请勿用于任何商业用途。
