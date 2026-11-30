# 解包出的插件 JS Bundle（研究资产）

本目录存放从**本机国服客户端**解包出来的插件 JavaScript，用于查证客户端自身的实现方式
（端点、请求体、显隐与门禁逻辑）。**不是产品代码，不参与编译，不被应用引用。**

| 项 | 值 |
|---|---|
| 文件 | `plugin-bundles-16.23-tencent.zip`（5.2 MB，原始 25.3 MB） |
| 来源 | `D:\WeGameApps\英雄联盟\LeagueClient\plugins\<plugin>\assets.wad` |
| 客户端版本 | LeagueClient **16.23**（Tencent / Releases 分支） |
| 解包方式 | `RW 0x0304` 容器 → 逐帧 zstd 解压 → 取每个插件最大的 JS 帧 |
| 内容 | 43 个 `rcp-fe-*` / `rcp-be-*` 插件的 JS bundle（另有 5 个插件无 JS） |
| 重新生成 | `../tools-re_all_bundles.py`（见 `../PLUGIN-BUNDLE-INDEX.md` 的清单） |

## 为什么放在仓库里

它们是**证据**，不是依赖：

- `FEATURE-PLAYBOOK.md` 里每个功能的请求体，都能在这里找到源码出处；
- 遇到"为什么这个端点在大厅能用、在选人不能用"这类问题，可以直接查实现而不是猜；
- 客户端升级后，可以重新解包并 diff，快速定位行为变化。

## 使用注意

- 这些是 Riot / 腾讯客户端的发行资源，仅作为 FACM 研究资产留档，不打入产品或发布附件；
- 里面包含客户端的压缩后代码，**没有**账号凭据、token 或个人信息；
- 大文件（5.2 MB zip）通过普通 Git 提交；后续如果频繁更新，应改用 release 附件而不是继续
  往历史里堆二进制。

## 文件对应关系

zip 内文件名即插件目录名（`rcp-fe-lol-champ-select.js` 对应 `plugins/rcp-fe-lol-champ-select/`）。
各插件的帧数、JS 体积、路由数见 `../PLUGIN-BUNDLE-INDEX.md`。

## 固定来源与开发分支恢复（2026-11-29）

- 原始上传提交：`bb7451e98199d68f3763919c7c28e172ced695bf`（2026-11-28 14:36:02 UTC），旧分支 `feat/champ-select-mute-20261128`。
- 原始 ZIP Git blob：`ae94f171d251ee7877e50a4d2c34a58623e49be8`，5,473,522 字节。当前开发分支应保留同一 blob、同一路径；不重新压缩，不改变文件内容。
- 固定来源：[原始提交中的 ZIP](https://github.com/xianyumht-cmd/facm/blob/bb7451e98199d68f3763919c7c28e172ced695bf/docs/lcu/bundles/plugin-bundles-16.23-tencent.zip)；即使活动分支切换也应按固定提交和 blob 核查。
- 原始清单宣称 43 个 JS、解压 25.3 MB；本次恢复先通过 Git 树核对文件身份；随后用户提供相同 ZIP，已独立验证全部 43 个 JS 成员 CRC，解压总计 26,556,263 字节，SHA-256 2674d8e1ca80e06b2441962fbe530bb01cb1b51ba13388c2647200c2a40c523e。文本型连接器读取 ZIP 返回空内容/非 UTF-8 错误，不能把这当成源文件不存在。
- 当前仓库已公开，原始 ZIP 已在仓库中；所有者明确要求同仓库内保留该既有资产的无损文本表示，以便文本接口读取。仍保留原始 Git 对象，不将研究资料打入 GGman、发布附件或额外分发。普通临时解压目录使用已忽略的 `artifacts/`。

在有正常仓库工作树和 Python 3 的分析环境中，从仓库根目录执行：

```powershell
git hash-object docs/lcu/bundles/plugin-bundles-16.23-tencent.zip
python -m zipfile -t docs/lcu/bundles/plugin-bundles-16.23-tencent.zip
python -m zipfile -l docs/lcu/bundles/plugin-bundles-16.23-tencent.zip
python -m zipfile -e docs/lcu/bundles/plugin-bundles-16.23-tencent.zip artifacts/hlmd-16.23
```

第一条必须与上述 blob 相同，列表与完整性校验应通过后再使用。优先分析 loot/objectives/store，再复审 champ-select/parties/social/navigation/postgame；用具体 JS 成员、符号或偏移记录调用链、请求体、可用条件、响应处理、事件和 UI 生命周期。区分源码支持、CI 和真实国服验证。若当前环境无法解压，应明确记录工具限制，改用可克隆仓库并解压的工作环境，而不是用公开旧版 schema 猜测现代国服字段，也不重复要求上传已存在的文件。

## 长期文本入口（2026-11-29）

[HLMD source-index](../source-index/README.md) 是后续开发的固定文本入口，[contracts](../contracts/README.md) 汇总已审查语义。使用 `python docs/lcu/tools-hlmd-index.py --verify-archive` 核对原始 ZIP；`--scan` 生成元数据，`--private-chunks` 仅在忽略目录生成完整原始文本分片。已验证的文档与定位数据可跨会话直接读取；未审查逻辑仍需真实源码。所有者已明确要求既有 ZIP 的无损文本表示存放于同一个 FACM 仓库，入口为 [完整源码文本清单](../source-text/16.23-tencent/manifest.json)（43 个成员、293 个 JSONL 分片，首次生成及逐字节还原校验已通过）。不得在 CI 日志、发布制品中打印或打包源码。保留原始文件，不要求重复上传。
