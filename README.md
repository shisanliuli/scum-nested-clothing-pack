# SCUM 套包 Mod

允许有网格物品栏的服饰容器装入已经装有物品的其他容器，适用于背包、腰包、箭袋、裤子、鞋靴、上衣和背心等游戏内支持物品栏的服饰。每个容器仍使用游戏原有的格数和最大承重。

Mod 开启 SCUM 资源中的 `CanContainNonEmptyEntries`。该资源字段没有嵌套深度上限，所以当前版本不设 5 层或 10 层限制。实际可嵌套深度受游戏原生容器处理影响，尚未完成游戏内和联机实测。

## 下载

[下载压缩包](https://github.com/shisanliuli/scum-nested-clothing-pack/releases/latest/download/SCUM-NestedClothingPack-v1.0.0.zip)

也可以在 [Releases 页面](https://github.com/shisanliuli/scum-nested-clothing-pack/releases)查看版本和校验信息。

## 安装

先解压下载的 ZIP，再将其中的 `pakchunk908-套包_P.pak` 放入 SCUM 客户端的 `SCUM\Content\Paks\~Mods` 文件夹。使用此前的套包模组时，请先移除旧 PAK，因为它覆盖相同的背包资源。

## 从源码构建

构建环境需要 Windows、.NET 8 SDK、repak.exe、SCUM 的 `_extract` 资源目录和包含 UAssetAPI 项目的 `SCUM_RE` 目录。使用 PowerShell 运行：

```powershell
./build_mod.ps1 -ExtractRoot 'D:\SCUM_RE\_extract' -RepakPath 'D:\Tools\repak.exe'
```

省略参数时，脚本会使用仓库旁的 `_extract` 文件夹，并尝试从 PATH 查找 `repak.exe`。构建器会处理服饰 `*_ES.uasset` 中有网格物品栏组件的资产，核验保留的容量和重量设置，再生成 PAK 与资源清单。

游戏资产和 AES 密钥不包含在本仓库中。
