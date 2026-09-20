# Issue #178：自运行 CloudBand Prefab 实施记录

> 状态：已实施并验证。  
> 关联 Issue：[将 CloudBand 抽象为可复用 Prefab 并由 CloudBackdropAnimator 引用](https://github.com/yaowen2014/BraidReplica/issues/178)

## 最终架构

本实现采用自运行的 `CloudBand` Prefab，而非由集中式 `CloudBackdropAnimator` 调度：

```text
CloudBand Prefab
└── CloudBand (MonoBehaviour)
    └── Runtime Events（仅 Play Mode 创建）
        └── Piece（SpriteRenderer）
```

每个 `CloudBand` 自行持有 Skin、事件参数、生成范围、动画参数与随机状态；在启用时创建事件池，在禁用或销毁时清理其 `Runtime Events` 子节点。

## 已完成内容

1. 新增 `Assets/Common/Scripts/Background/CloudBand.cs`，将事件池创建、更新、重置和回收迁移到单个 Band 实例。
2. 新增 `CloudBandEditor`：提供 Cloud Skin 选择、Sprite 数量和预览，以及独立的 Scene 视图生成范围手柄。
3. 新增基于场景路径、层级和同级索引派生的实例随机种子，避免复制相同 Prefab 后出现同步云团；可关闭派生模式以使用固定 Seed。
4. 已在 `Assets/Common/Prefabs/Background/CloudBands/` 创建并配置 7 个 CloudBand Prefab，并替换 `World3-Entry` 中原 Animator 对象。
5. 已删除 `CloudBackdropAnimator` 及其自定义 Editor；项目运行时不再存在集中式 Cloud Band 管理器。

## 验证结果

1. 场景包含 7 个 CloudBand Prefab 实例，且对应 7 个 Prefab 资源。
2. Play Mode 中每个 Band 创建的 Piece 数量等于 `Event Count × Pieces Per Event`。
3. 所有 Piece 均只使用自身 CloudSkin 对应的 `Cloud_RowXX_*` Sprite，未发现非云子图。
4. 7 个场景实例的派生随机 Seed 均不同。
5. Unity Console 为 0 errors、0 warnings。

## 使用方式

在 Project 面板复制任一 `CloudBand_*.prefab`，再将副本拖入场景即可独立运行。修改 Prefab 资产会影响其未覆写的场景实例；修改单个场景实例会形成 Unity 标准 Prefab Override。
