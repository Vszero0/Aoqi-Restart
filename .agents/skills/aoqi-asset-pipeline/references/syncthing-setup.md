# Windows ↔ macOS 双机 Syncthing 素材同步配置指南

本仓库采用 **GitHub（源码 + 内置 ArtUI/Prefabs/Configs）+ Syncthing（仅同步 `ExternalData/` 与精简 `LocalAssets/`，合计 ~1.7 GB）** 双机交替开发方案。

> **重要提醒**：Syncthing **不会**自动跨设备同步 `.stignore` 文件。在 macOS 上添加完两个共享文件夹后，请务必把下面对应的 Ignore Patterns 粘贴进去，**切勿同步 `LocalAssets/work/` 下约 13.5 GB 的临时渲染帧！**

---

## 1. 需要共享的 2 个文件夹

| Syncthing 共享目录 | Windows 路径 | macOS 路径（示例） | 同步体积 |
|---|---|---|---|
| `aoqi-external-data` | `D:\Projects\unity_projects\Aoqi-Restart\ExternalData` | `~/Projects/Aoqi-Restart/ExternalData` | ~1.08 GB |
| `aoqi-local-assets` | `D:\Projects\unity_projects\Aoqi-Restart\LocalAssets` | `~/Projects/Aoqi-Restart/LocalAssets` | ~630 MB（排除 `work/**` 后） |

*(注：切勿将整个 `Aoqi-Restart` 仓库、`.git/` 或 `Library/` 放进 Syncthing 或任何网盘！)*

---

## 2. 必填 Ignore Patterns（macOS 端复制粘贴）

### `LocalAssets`（`aoqi-local-assets`）
```text
(?d).DS_Store
(?d)Thumbs.db
(?d)desktop.ini
(?d)__pycache__
(?d)*.pyc
(?d)*.pyo
(?d)*.tmp

!/work/*.py
!/work/handoffs
!/work/handoffs/**

/work/**
```

### `ExternalData`（`aoqi-external-data`）
```text
(?d).DS_Store
(?d)Thumbs.db
(?d)desktop.ini
(?d)*.tmp
```

---

## 3. macOS 端首次接入 3 步清单

1. 安装与 Windows **完全一致的 Unity 版本**：`2022.3.62f2`（2D URP），以及 Python 3.12（`Pillow` / `numpy` / `requests`）与 Java（供 `LocalAssets/tools/ffdec/ffdec.jar` 使用）。
2. `git clone` 仓库至本地目录（如 `~/Projects/Aoqi-Restart`），用 Syncthing 接收上面两个共享目录并填好 Ignore Patterns。
3. 首次打开 Unity 编辑器让它生成本地 `Library/` 后，后续在 macOS 上校验 C# 5 程序集编译与全部 EditMode 单测，直接运行跨平台校验脚本：
   ```bash
   python3 "$(git rev-parse --show-toplevel)/.agents/skills/aoqi-codex-and-verify/scripts/verify_unity_build.py"
   ```
   *(若使用额外 git worktree，同样可在 worktree 根目录放被忽略的 `external_root.txt` 指向 `../Aoqi-Restart/ExternalData`。)*
