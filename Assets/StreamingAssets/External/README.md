# 已迁移至 `<项目根目录>/ExternalData/`

为避免 Unity Editor 对大量外部图片扫描并生成 `.meta` 文件，同时支持便携多 Mod 热叠加，所有本地外挂视听资源与 Mod 包现统一存放在项目根目录（或打包后 `.exe` 同级目录）下的 [`ExternalData/`](../../../ExternalData/README.md)。

请勿再将外部素材放入 `Assets/StreamingAssets/External/`。
