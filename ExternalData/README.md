# ExternalData（外挂资源包与 Mod 根目录）

此目录用于存放所有**本地外挂视听资源包**与 **Mod 覆写包**（除本说明文件外，其余内容全部被 `.gitignore` 忽略，**不会上传到 GitHub**，也完全脱离 Unity `Assets/` 目录，零 `.meta` 扫描开销）。

## 目录结构

```text
ExternalData/
├── load_order.json           # 启用的资源包与 Mod 加载顺序（靠后者优先覆盖）
├── packs/
│   └── base/                 # 基础资源包（Spritesheet 合图 + 音频 + UI皮肤 + 可选数据）
│       ├── pack.json
│       ├── ui/battle/bg_default.png
│       ├── audio/{bgm,sfx}/
│       ├── vfx/common/common_vfx_atlas.{png,json}
│       ├── units/<id>/{actions_atlas,vfx_atlas}.{png,json}
│       └── data/             # 可选：覆写/扩展 roster.json 等数据表
└── mods/
    └── <mod_id>/             # 任意数量自定义 Mod（与 base 完全同构，按 ID 增量合并/覆盖）
```

## 运行期查找顺序

1. 若项目根目录或打包 `.exe` 同级存在 `external_root.txt`，优先使用其中指定的路径；
2. 否则默认读取项目根目录（开发期）或可执行文件同级目录（打包版）下的 `ExternalData/`；
3. 若尚未放置基础资源包，游戏将自动回退到内置极简占位 UI 与 `docs/design/mvp-roster.json` 默认数据，仍可正常运行战斗沙盒。
