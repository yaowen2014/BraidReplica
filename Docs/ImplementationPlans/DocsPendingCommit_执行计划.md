# Docs 未提交文档入库执行计划

日期：2026-09-21
状态：**待确认**——用户确认后执行
依据：`ENGINEERING_RULES.md` 的 `Document Placement Rule`、`Docs/README.md`

## 一、目标

把 `Docs/` 下尚未入库的 147 篇文档一次性提交进版本库，让其他人 clone 后能看到执行计划、PRD 与知识点沉淀。除第三节列出的例外项外，不改动文档内容与目录归属。

本计划文档本身也存放在 `Docs/ImplementationPlans/`，会随这次提交一起入库。

## 二、现状盘点（2026-09-21 实测）

1. 147 个条目全部是未跟踪新增（`git status` 里的 `??`），没有"已跟踪但被修改"的文档
2. 分布：`Docs/ImplementationPlans/` 106、`Docs/PRD/` 31、`Docs/Knowledge/` 8、`Docs/` 根目录 2
3. 内容全部是 Markdown 文本，总体积约 1.1 MB；唯一的非文本文件是 `Docs/ImplementationPlans/ImplementationPlans.zip`
4. `Docs/` 不在 `Assets/` 下，不涉及 `.meta`；也不需要改 `.gitignore`

## 三、需要确认的例外项

这 6 个文件的仓库内引用数均为 0（已用 `rg` 逐个核查），因此移动它们不需要同步改任何引用。

| # | 文件 | 情况 | 建议 |
| --- | --- | --- | --- |
| 1 | `Docs/ImplementationPlans/ImplementationPlans.zip` | 44 KB 压缩包，内含 6 篇 TimeRewind 文档，而这些 `.md` 已经在同一目录里，属于重复归档 | **不提交**；压缩包不可 diff，且会与正文漂移。留在本地或直接删除由你定 |
| 2 | `Docs/TimeRewind_StateField_Audit.md` | 直接躺在 `Docs/` 根下，按规则应进类型子目录 | 迁到 `Knowledge/`（状态梳理类沉淀） |
| 3 | `Docs/TimeRewind_StateMemoryInventory.md` | 同上 | 迁到 `Knowledge/` |
| 4 | `Docs/PRD/TimeRewind_UniversalStateCompression_ExecutionPlan.md` | 执行计划放在 PRD 目录 | 迁到 `ImplementationPlans/` |
| 5 | `Docs/ImplementationPlans/CloudPlatform_FullSpriteCrop_PRD.md` | PRD 放在执行计划目录 | 迁到 `PRD/` |
| 6 | `Docs/ImplementationPlans/KC040_Physics2D_CollisionLab_PRD.md` | 同上 | 迁到 `PRD/` |
| 7 | `Docs/ImplementationPlans/Player_PlatformEdgeJumpCollisionValidation_KnowledgeCheck_PRD.md` | 同上 | 迁到 `PRD/` |

## 四、执行步骤（确认后按此顺序）

1. 处理例外项：迁移第 2~7 项共 6 篇文档到对应类型目录；第 1 项 zip 跳过
2. 暂存：`git add Docs`，再剔除 zip，确保它不进提交
3. 验证：
   1. `git status -- Docs` 只剩 zip 未入库
   2. 抽查 3 篇文档内容完整（标题行正常、没有被截断的正文）
   3. 确认 `Docs/` 下没有产生空目录
4. 提交（一条），提交信息见第五节
5. 提交后核对：`Docs/` 树与本地一致，此前提交信息里引用过的 `Docs/ImplementationPlans/...` 路径依然有效

## 五、提交信息草案

标题：

```
docs(knowledge): 入库 Docs 下 147 篇未提交文档
```

正文三段：

1. 背景：这批文档一直只在本地存在，别人 clone 后看不到 `Docs/` 里的执行计划、PRD 与知识点沉淀。
2. 关键取舍：顺带把类型归位——3 篇 PRD 回 `PRD/`、1 篇执行计划回 `ImplementationPlans/`、2 篇状态梳理进 `Knowledge/`；`ImplementationPlans.zip` 与正文重复，不入库。
3. 验证：`git status -- Docs` 无剩余未入库文档；抽查文档首尾完整；仓库内引用路径不变。

若最终选择"原样入库、不归位"，标题与正文相应改为原样入库的说法。

## 六、风险与边界

1. 一次提交 147 个文件规模较大，但全部是既有文本，无代码风险，也不需要跑 Unity 验证
2. 若其中有你不希望入库的草稿（例如内部评审记录、临时分析），请在确认时点名，我会剔除
3. 本次不动 `Docs/` 之外的任何文件；工作区里你自己的三份关卡场景与 TextMesh Pro 资源保持未提交状态
