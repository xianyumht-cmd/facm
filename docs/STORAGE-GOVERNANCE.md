# GGman DLM — P0 storage lifecycle and capacity governance

Owner approved continuous execution through signed release in Issue #380. Baseline 3.5.97 / 9f7980f0640eb97fdaacf1a6b11342009aff0b7b. This is a single task branch. No telemetry expansion or external collection service is in scope.

## 生产基线 / 当前阶段
GGman 3.5.97，main 9f7980f0640eb97fdaacf1a6b11342009aff0b7b；正式发布 run 47279896790 success；online/version.json enabled=true。本任务先审计和规划；未修改生产代码。源代码证据不等于实机磁盘测量。

## 已核实的生产代码证据
- RuntimePaths.cs: settings.ini、ui-text.ini、data、logs、runtime、runtime/cache、runtime/updates、runtime/diagnostics、runtime/pethost 位于程序基准目录。LocalEscProfileStore.cs: esc-primary.json 与 esc-recovery.json 为根目录用户数据，固定文件滚动，禁止通用清理删除。PortablePaths.cs 与 RuntimePaths.cs 基准取法不同，需验证一致性。
- AppLog.cs / CompactTraceLog.cs: 两类每日日志各 4 MiB 主文件+单个轮转备份，没有跨日期保留/总量收敛证据；Updater/Program.cs: update-installer.log 直接 AppendAllText。
- DiagnosticsExportService.cs: 每次 ZIP 最大 8 MiB、唯一名称，无目录配额/过期回收证据。EscSettingsBackup.cs SaveLocal: 时间戳+随机 ID 备份；单次有限，旧历史无保留期限/数量上限证据。新主要配置机制不受影响。
- UpdateInstaller.cs: 单包 512 MiB 上限、按版本命名、普通异常清理下载临时文件；Updater/Program.cs 成功后清理 source 和 rollback，失败/异常退出残留需独立恢复状态识别，禁止删除唯一可用回滚。
- UnifiedWebView2Bundle.cs: %LOCALAPPDATA%/FACM/UnifiedWorkspaceWebView2 和 WebView2Native/<hash>；无已核实版本目录回收及浏览器数据总量治理。不得清理正在加载的 DLL/浏览器配置。
- LeagueConversationArchive.cs: %LOCALAPPDATA%/GGman/ConversationArchive，单账号 DPAPI 加密，30天/1000条/32MiB限制，在 Apply 时裁剪；跨账号总量与长期不访问账号的物理回收缺失证据。
- LeagueHighlightStore.cs: %LOCALAPPDATA%/GGman/Highlights，60文件/256MiB/7天策略在提交新捕获时执行，Begin 清理超过1小时的 .pending，缺少独立于捕获的维护周期证据。
- MayhemImageCache.cs: runtime/cache/mayhem-images，180条/256MiB/6小时，写入后清理；停止访问时过期实体仍可能留盘；.tmp异常退出残留待核。MayhemCompactRankingCache.cs: %LOCALAPPDATA%/GGman/cache/mayhem-top10-v1.json，32KiB、24小时有效期，拒读过期不等于删除。
- SpritePetAssetService.cs: runtime/animal-sprites，单次下载受限，按名称覆盖；旧资源及临时文件的目录级规则待补。PetHost/VPetAssetBootstrapper.cs: runtime/pethost/Assets/vpet-<commit>、Cache、partial、旧 LocalAppData 迁移，需核实跨版本保留及资产/用户设置边界。
- PersonalStatsStore.cs: personal-stats.json 和 last-known-good，读入8MiB限额；活跃日期/账号历史持续累计，需证明写入字节上限与达到上限时无重置丢失。LeagueEncounterHistoryStore.cs: 10000条/4MiB，.bak；需核实达到字节上限时保持可写。LeaguePlayerTagStore.cs: 3000条/1MiB；用户标签不可自动淘汰。LeagueQueueHistory.cs: 256条/14天。
- SafeCleanupService.cs 是游戏清理修复，不能复用其删除路径作为 GGman 自身通用清理。额外存储入口仍需在具备完整 checkout 的环境全量扫描（GitHub code search 返回空，不能据此断言不存在）。

## WP0 全量盘点（必做）
固定生产源码，对整个 src、脚本、WebView2、更新器、PetHost、依赖包和生产配置扫描所有写入、日志、下载、解压、临时、缓存、迁移、备份、导出路径；排除测试夹具。产出 machine-readable storage catalog：owner、路径/卷、文件名匹配、数据分类、schema、增长触发、单文件/总量/数量/年龄限制、回收时机、恢复性、并发租约、异常策略、测试。通过真实 Windows 运行只读采样每类字节/数量/最老时间/可用空间；不采集用户内容，不上传敏感路径。未观测明确标记 unknown。

## WP1 目录治理与保护
原则：GGman 自身拥有的数据尽量集中在程序目录；已有根目录 settings.ini、ui-text.ini、esc-primary.json、esc-recovery.json 保持原位；data/ 用户持久数据，logs/ 日志，runtime/ 可再生运行资源，现有目录不无故重构。统一 RuntimePaths/PortablePaths 语义；核验安装目录可写权限，禁止悄悄回退系统盘。WebView2、聊天归档、精彩捕获、海斗排行等迁移逐项确认安全性；先复制/验证/原子发布/切换，冲突不覆盖，不在确认成功前删除旧数据。保持 DPAPI CurrentUser 和账号隔离；浏览器关闭后才迁移，多个实例共享路径须验证。系统运行库、游戏目录、用户指定导出目录不纳入自动清理。

## WP2 生命周期/容量规则（以下阈值为初始建议，依据实机测量校准）
- 日志：普通+compact 14天，合计128MiB，保持诊断今天/昨天可读；更新器日志单文件轮转及总量上限。保留崩溃诊断必要证据。
- 诊断 ZIP：保留最近10份、30天、80MiB，先展示规则；用户主动导出的外部文件不清理。旧 ESC 历史属于可恢复用户数据，先统计并允许预览/导出；默认不静默删除既有历史，后续明确有限保留策略；主要/最近恢复配置永远保护。
- 海斗图片等缓存：沿用原有180/256MiB/6h规则，补维护周期与精确残留识别；排行保留有效快照；旧版本宠物资源按引用/版本证据回收，配置与用户资产保留。
- 精彩捕获：沿用7天/60/256MiB；新增与捕获行为独立的回收；用户导出/明确保留的作品不受影响。
- 聊天：遵循原30天/1000条/单账号32MiB；设计全局容量（建议128MiB软阈值）与冷账号过期处理，不能按文件mtime冒充消息年龄、不能因无法解密就删除。安全保留未过期记录，超预算报告/拒绝新写入或明确授权后回收。
- 更新：按所有权和事务状态保护当前候选、签名校验、活跃下载、正在使用的 updater 和回滚；安全回收过期无引用安装包/临时文件。单包512MiB限制保持；预算包含复制/回滚峰值与所在卷可用空间，低空间先回收可再生缓存、再拒绝非必要新写入，禁止破坏可用版本。
- 用户统计/标签/配置：保留历史语义，不把用户数据当缓存；明确到达上限时的分片/聚合/拒写/提示及迁移恢复策略。
- 所有阈值应有集中可审计的默认值和来源；勿无界新增日志/监控文件。

## WP3 生命周期执行器及可观测性
启动后空闲异步执行，长驻时低频定期维护（建议每24小时），写入方触发必要局部容量检查。单执行者、时间/文件数/IO预算、取消与退避；严格白名单，规范化路径、拒绝 reparse point/符号链接/目录逃逸、活跃租约和文件修改二次核对；不按后缀全盘递归删除。dry-run 与真实删除共用判定，失败不阻断其他独立可清理项；准确区分已删除/跳过/失败/未知。先回收过期且可再生数据，保护持久用户数据及事务文件。清理修复或诊断区域提供只读类别总量、容量限额、最后维护结果、可回收量/受保护量/未知，手动清理需预览确认，不暴露用户文件内容。维护自身状态固定大小/有界，不依赖云端。

## WP4 验证与交付
隔离临时目录测试：跨日/账号/版本累计、限额边界、冷数据、时钟变化、磁盘满、权限/锁/崩溃/重启、并行写入、重解析点、迁移中断/冲突、更新回滚、未知文件保护、dry-run一致性、重复执行幂等、旧数据兼容、资源消耗。Windows真实生产采样及WebView2/桌宠/更新流程验收；不虚构增长或节省量。精确HEAD所有CI后同一任务分支合并，现有签名发布流水线产出一键更新 Release，核验 manifest 与资产哈希；不手改生产manifest。更新 canonical PROJECT_STATE、DECISIONS、ARCHITECTURE、OPERATIONS、PITFALLS 与规则目录。全量治理规划先落盘再实现，禁止将部分达标声称为全面完成。

## Execution boundary

WP0: repository tree enumerated (1231 entries, not truncated; 576 initial source/config candidates). Text connector can inspect known files; local Git checkout is unavailable (DNS resolution failed). Run the source inventory scanner on an actual CI checkout; review all unmatched writers and reconcile the storage catalog before declaring WP0 complete. Source matches are evidence candidates, not proof of runtime ownership. Record field measurement as pending until operator Windows acceptance. WP1–WP4 remain open until each has evidence. Do not activate a release request for a partial DLM implementation.

## Candidate checkpoint — PR #381

Initial full checkout scan run 47287358173 (merge checkout 0b10778a): 586 candidate files, 0 unread, 756 matching lines, 28 unassociated runtime paths. Reviewed all 28 paths and expanded the catalog from 26 to 33 asset groups. Next scan 47288600503: 589 files, 0 unread, 775 candidate lines; three unassociated paths were newly introduced maintenance, retention and census code. A file-level lexical inventory is not proof of each call-site semantic review. Native libraries and real Windows field measurements still need coverage.

Candidate implementation: bounded owner-specific flat-directory retention (4096-entry scan, 128-delete and cooperative 3-second work budgets; no broad recursive delete); daily/compact log 14 days / 128 MiB with today and yesterday protected; standalone updater log rotation; managed diagnostic ZIPs 30 days / 10 / 80 MiB; public/image cache quota admission and cold cleanup under writer gates; exact inactive version-package retirement (7 days, download residue 1 day, 3 files / 512 MiB) protected by download/replacement gate and validated receipts, excluding root rollback files. Optional cache writes reserve 16 MiB, updater 32 MiB plus actual staging/rollback size. Normal host timer after 1 minute and every 24 hours. Root directory authority unified; friend preferences and Mayhem rank cache copy to portable root without replacing an existing target or deleting legacy data. Metadata-only bounded census appears under Glass cleanup and diagnostic export; partial data explicitly labeled. Tests are committed, exact-head CI pending.

## 3.5.98 release candidate — implemented scope and boundaries

Dot checkpoint `38c08f9` passed five CI checks and corrected census path/depth boundaries. Subsequent implementation covers all 33 catalog groups with explicit protection or lifecycle policy. The audit now rejects unmatched runtime paths, and remains a lexical inventory rather than proof of native runtime behavior. Windows build at `7ec0f16` succeeded; final exact-head CI is required.

Chat uses DPAPI owner verification and 30-day message timestamps, 128MiB aggregate admission, cold maintenance and verified portable transfer; highlights use 7d/60/256MiB with active capture protection. ESC history refuses new writes above 256/64MiB without erasing existing backups. Personal stats fail safely at 8MiB; encounter history keeps a bounded recent prefix. Manual preview uses a single-use short-lived fingerprint ticket on four owner-scoped lanes (logs, diagnostics, public and image caches); native and Glass share confirmation. Update download/replacement/maintenance coordinate with a cross-process lock; unique rollback is preserved, and only byte-identical verified recovery duplicates retire. Capacity choices are initial engineering thresholds, not measured field consumption.

New WebView2 profiles and loaders are portable. Existing shared browser profiles remain in their original location, with supported DiskCache-only expiration; no live profile move. Old components without a verified content receipt, migration conflicts, unknown files and locked assets are deliberately preserved, not classified as garbage. PetHost component and download admission are bounded; old versions need inactive owner plus matching receipt. Pinned VPet upstream PNGAnimation.cs at `ac77ba144ed39f61624d93542c008b38be4d85aa` confirms numeric generated PNG naming; startup graph cache sweep uses this pattern, but the actual installed dependency/runtime growth still needs field observation. Third-party browser/graph caches have maintenance targets, not hard live-session caps. Existing user history above budget is protected and new writes may be refused.

Release request 3.5.98 is non-forced and subject to five exact-head checks, signed publisher and manifest verification. Windows/Tencent field acceptance, real storage measurement, shared-profile offline migration feasibility, third-party live growth and pre-receipt component cleanup are not established by source or CI; preserve those files and track field findings rather than asserting complete real-world remediation. No user machine files were deleted during repository work.

### HLMD optional draft-evidence sample

The consented collector owns only `data/draft-evidence.jsonl` plus its fixed `.lock` and `.pending` siblings. It retains at most the latest 1,024 rows and refuses a file or replacement over 2 MiB. Count-only diagnostics do not expose rows. Writes check the optional disk reserve and regular-file paths. A single exclusive lease protects read/replace and reclaim of the exact staged residue after interruption. A failed replacement leaves the committed file in place. Earlier external sample files are not migrated or removed; they may be passed manually to the offline evaluator.
