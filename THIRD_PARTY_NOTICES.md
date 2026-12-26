# 第三方素材与字体说明

## CraftPix 免费素材包（仅本地使用）

本项目的 1-1 至 1-6 像素风外观使用了下面三套 **CraftPix 免费素材包** 中的部分
PNG 帧图。为了遵守 CraftPix 的免费素材许可，**原始 PNG / PSD 与从它们裁剪
出来的运行时素材都不提交到公开仓库**，只保存在本地工作区（`game/art/third_party/`
与 `_work/` 均已被 `.gitignore` 忽略）。

| 素材包 | 页面 | 本项目用途 |
|---|---|---|
| Free Medieval Fortress Top-Down Pixel Minigame Kit | https://craftpix.net/freebies/free-medieval-fortress-top-down-pixel-minigame-kit/ | 草地/土路/石地、城堡主楼、石墙、木栅栏、树木、岩石、木桶、木箱、花、火把 |
| Free Archer Towers Pixel Art for Tower Defense | https://craftpix.net/freebies/free-archer-towers-pixel-art-for-tower-defense/ | 猎弓台/强弩台塔身与塔上的弓手动画 |
| Free Field Enemies Pixel Art for Tower Defense | https://craftpix.net/freebies/free-field-enemies-pixel-art-for-tower-defense/ | 掠袭者/盾卫/火把兵/工兵共用的绿色哥布林基础帧（站立、行走、攻击） |

许可说明页面：https://craftpix.net/file-licenses/

使用边界（以 CraftPix 当前许可页面为准）：

- 允许在个人与商业游戏中使用的通用免费许可；可以修改并随游戏发布；
- 不强制署名；
- 不得把素材源文件本身再分发、转售或打包给其他人；
- 不得用于素材包许可中禁止的其他用途。

本仓库只包含代码、我方原创像素图标/水晶、字体和游戏截图。截图包含上述
第三方素材的游戏内派生画面，用于展示本项目；原始素材请从上面的官方页面
自行下载。

### 本地准备流程

1. 从上述三个页面下载免费包并解压到 `_work/asset_research/extracted/`；
2. 安装 Python 3 和 Pillow（`python -m pip install Pillow`）；
3. 在项目根目录运行：

   ```powershell
   python tools\prepare_pixel_assets.py
   ```

   脚本会从本地素材包中裁出 43 张运行时 PNG，写入被忽略的
   `game/art/third_party/pixel_art/`。也可以用 `--source` 指向其他解压目录。
4. 启动游戏。素材缺失时 `PixelArt.cs` 会自动回退到仓库里原有的矢量棋盘和单位，
   不会导致游戏无法运行。

## 字体

**Fusion Pixel 12px Proportional SC**（TakWolf）

- 仓库：https://github.com/TakWolf/fusion-pixel-font
- 分发来源：Fontsource npm 包 `@fontsource/fusion-pixel-12px-proportional-sc`
  6.0.0 的 Latin 与 CJK subset WOFF2；
- 许可：SIL Open Font License 1.1，完整文本见
  [`game/fonts/OFL.txt`](game/fonts/OFL.txt)；
- 仓库内文件：`game/fonts/fusion-pixel-12px-proportional-sc-latin.woff2` 与
  `game/fonts/fusion-pixel-12px-proportional-sc-extra.woff2`。

WOFF2 的选择与加载方式记录在 [`game/fonts/README.md`](game/fonts/README.md)。
字体缺失时界面会退回系统字体。

## 本项目原创像素画

下列图片由 [`tools/generate_original_art.py`](tools/generate_original_art.py)
按本项目自己的几何与配色绘制，随仓库分发：

- `game/art/original/crystal_core.png`（蓝色水晶基地）
- `game/art/original/icon_coin.png`
- `game/art/original/icon_heart.png`
- `game/art/original/icon_shield.png`

除此之外的 C# 代码、场景、构建脚本与运行说明均为本项目自身的代码与文档。
