# FACM 动画桌宠素材清单

本文件记录 FACM 内置动画桌宠的来源、作者和许可证。正式内置目录只接受许可证明确且允许重新分发/商用的素材；当前第一批统一使用 CC0。

| FACM 宠物 | 作者 | 来源页 | 动画结构 | 许可证 |
| --- | --- | --- | --- | --- |
| 猫咪 | alizard | https://opengameart.org/content/pixel-cat-0 | 5 帧跑动 | CC0 |
| 狗狗 | rmazanek / Shepardskin / Hellkipz | https://opengameart.org/content/dog-3 | 6×6 动画表，FACM 使用 Walk 行 | CC0 |
| 蜘蛛 | KillGorack | https://opengameart.org/content/iso-spider-spritesheet | 8 方向 × 13 帧 = 104 帧 | CC0 |
| 蚂蚁 | DudeMan | https://opengameart.org/content/walking-ant-with-parts-and-rigged-spriter-file | 多方向行走 Sprite Sheet | CC0 |
| 绿苍蝇 / 灰苍蝇 | ARoachIFoundOnMyPillow | https://opengameart.org/content/16x16-flies | 每种 3 帧飞行动画 | CC0 |
| 胡蜂 | Nerveona | https://opengameart.org/content/flying-hornetwasp | 2 帧高速振翅 | CC0 |
| 小鸟 | rmazanek | https://opengameart.org/content/bird-2 | 11×8 动画表，FACM 使用 Fly/Flap 行 | CC0 |

## 运行方式

- FACM 不要求用户登录 OpenGameArt。
- 第一次选择对应宠物时，FACM 直接下载公开素材文件并缓存到运行目录的 `animal-sprites`。
- 后续运行优先使用本地缓存。
- 桌宠运行由 FACM 自己的 `SpritePetWindow` 完成，不依赖 Canva、Desktop Homunculus、Vulkan 或外部 3D 引擎。
- 普通猫狗使用横向逐帧动画；蜘蛛、蚂蚁根据移动方向切换 Sprite Sheet 的方向行；飞虫使用更短的方向决策周期和高速动画帧率。

## 质量门槛（2026-12-04）

正式发布的 Windows CI `--animal-pet-test` 不访问外部桌宠素材网站。六种主推 Sprite 使用真实内置素材；七种旧版兼容 Sprite 使用确定性 PNG 网格测试图，复用正式解码、透明渲染、帧/方向映射及动画签名检查。保留目录、许可字段、复位及原有飞行质量检查。新增真实下载代码的模拟 HTTP 响应头/正文停顿、调用者取消与错误网格回归测试。测试图只在测试内存中生成，不是实际用户素材，不写入用户缓存。

独立的 `--animal-pet-source-test` / Animal Pet Source Probe workflow 不使用缓存，逐项请求七种兼容宠物真实素材，验证解码、网格、透明度、动画和方向行。失败单独显示，不阻塞发布；这不代表真实素材可用。可手动运行或按日监测。主推内置素材不依赖此网络检查。

运行时请求头和正文共享12秒下载预算，正文流支持取消和20 MiB大小限制；调用者取消向上传递，单次下载超时正常返回不可用结果。只有成功解码、网格合法的完整资源才能写入缓存；临时文件使用独立名称并清理。保留原有目录、许可来源和兼容宠物 ID。
