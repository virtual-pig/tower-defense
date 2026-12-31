# 第三方素材与字体说明

## RPG Pixel Pack（CC0 1.0，运行时像素素材）

本项目的守城与攻城像素画面以同一套 **RPG Pixel Pack** 为基础，并补充了少量项目原创的攻城器械像素画：

- 作者：Jaineil Ran（JaKing）
- 来源：<https://github.com/JaiGod/rpg-pixel-pack>
- 采用版本：`7f7c682`
- 许可：图片与动画素材为 **CC0 1.0 Universal（公有领域）**；上游的 Godot 示例源码为 MIT。本项目只取用了图片素材，没有复制上游的 Godot 工程代码。
- 上游声明与完整 CC0 文本：
  [`LICENSE-rpg-pixel-pack.txt`](game/art/cc0/LICENSE-rpg-pixel-pack.txt)、
  [`LICENSE-CC0-1.0.txt`](game/art/cc0/LICENSE-CC0-1.0.txt)

CC0 允许复制、修改、分发和商用，不要求署名。本项目仍然保留来源说明，方便以后核对和更新。

### 仓库里实际使用的素材

运行时图片位于 [`game/art/cc0/pixel_art/`](game/art/cc0/pixel_art/)，共 101 张 PNG，**已随 Git 提交**，因此新克隆的仓库无需下载素材包或运行生成脚本就能显示完整像素画面。对应关系见同目录的 [`SOURCES.txt`](game/art/cc0/pixel_art/SOURCES.txt)：

| 游戏用途 | RPG Pixel Pack 来源 |
|---|---|
| 草地、土路、石板地 | `environments/tilesets/forest.png`、`castle.png` |
| 基地城堡与主楼 | `buildings/castles/castle_royal.png` |
| 木栅栏、石墙、岩石 | `village.png`、`castle.png` 的 32px 地块；去掉草地底色后裁切使用 |
| 铁墙 | 由同一块石墙派生：冷色化并加入黄铜铆钉 |
| 树木、水井、木桶、木箱 | `environments/props` 与 `furniture` |
| 猎弓台 / 强弩台 / 床弩台 | `buildings/wizard_towers/tower_druid.png`、`tower_arcane.png`、`tower_frost.png` |
| 弓手 | `characters/presets/ranger/ranger_woodland_male.png` |
| 木矛兵 / 石矛兵 / 铁矛兵 | 用 `characters/layers/male` 里的身体、腿、衣甲、头盔、头发、长矛与盾牌图层拼装；铁矛兵为板甲、角盔和圆盾 |
| 普通士兵 / 盾卫 / 火把兵 / 工兵 | `goblin_grunt`、`orc_warrior`、`goblin_shaman`、`goblin_bomber` |
| 旗手 | `monsters/goblins/goblin_chief.png` 的 48px 动画帧；红色旗帜来自 `animations/props/flag_red.png` |
| Boss「破城者·先锋」 | `monsters/bosses/boss_stone_golem.png` 的 64px 帧，按 48px 帧尺寸最近邻缩放 |
| 火把、营火 | `animations/torches/torch_stand.png`、`animations/fire/campfire.png` |
| 花与地面装饰 | `environments/tilesets/forest.png` 的装饰草地格 |
| 蓝图图标 | 由上述木栅栏、石墙、铁墙、三档矛兵、三档塔身图片缩放生成 |
| 攻方兵种图标（8 张） | 普通士兵/盾卫/火把兵/工兵/Boss 取自各自怪物 sheet 的第 0 帧；旗手图标由 `goblin_chief` 侧向待机帧与 `banner_red.png` 合成 |
| 投石车 / 攻城锤（各 6 张定向动画 + 1 张图标） | **项目原创像素画**，由 [`tools/prepare_cc0_assets.py`](tools/prepare_cc0_assets.py) 使用与 RPG Pixel Pack 相同的 32px 风格色板绘制，按 CC0 1.0 贡献到公有领域 |

本项目对上游素材只做了美术资源层面的加工：裁切图块、去掉图块底色、拼装角色分层、给头发图层换棕色、把石墙冷色化并加铆钉生成铁墙、按游戏现有帧尺寸做最近邻缩放、裁切动画行、从同一包的怪物帧生成攻方图标。投石车和攻城锤是项目自己用代码绘制的原创像素画；没有修改上游许可或引入其他美术包的素材。

### 重新生成（可选）

仓库已经带有运行时图片，**正常游戏和构建不需要这一步**。只有想替换、调整或重新生成素材时，才需要 Python 3 和 Pillow：

1. 下载并解压上游素材包，例如解压到 `_work/cc0_research/rpg_pixel_pack/`；
2. 安装 Pillow：`python -m pip install Pillow`；
3. 在项目根目录运行：

   ```powershell
   python tools\prepare_cc0_assets.py
   ```

   脚本会自动在默认目录中找到带 `pack_manifest.json` 的解压文件夹，重新生成
   `game/art/cc0/pixel_art/` 下的全部 PNG 与 `SOURCES.txt`，并同步上游许可文本。
   也可以用 `--source` 指向其他解压目录或它的上级目录。

如果以后移除了运行时图片，`PixelArt.cs` 会回退到仓库里的矢量棋盘和单位；逻辑与测试不依赖这些图片。

## 字体

**Fusion Pixel 12px Proportional SC**（TakWolf）

- 仓库：<https://github.com/TakWolf/fusion-pixel-font>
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

投石车、攻城锤和旗手等攻方单位的运行时 PNG 在 `game/art/cc0/pixel_art/` 中，与 CC0 派生素材一起提交，来源说明同样记录在 `SOURCES.txt`。

除此之外的 C# 代码、场景、构建脚本与运行说明均为本项目自身的代码与文档。
