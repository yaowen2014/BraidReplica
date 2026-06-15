# KC031 IgnoreTimeRewind 生成链继承验证

## 目标

验证以下生成器在挂有 `IgnoreTimeRewind` 时，运行时生成物也会继承同样语义：

1. `Cannon`
2. `CloudPlatformCannonSpawner`
3. `ProjectileCannonSpawner`

## 场景内容

场景路径：

`Assets/KnowledgeChecks/Checks/KC031_IgnoreTimeRewindGeneratedObjectInheritance/Scenes/KC031_IgnoreTimeRewindGeneratedObjectInheritance.unity`

包含三组左右对照：

1. `EnemyCannon_Normal` 和 `EnemyCannon_IgnoreTimeRewind`
2. `CloudPlatformCannon_Normal` 和 `CloudPlatformCannon_IgnoreTimeRewind`
3. `ProjectileCannon_Normal` 和 `ProjectileCannon_IgnoreTimeRewind`

左侧为普通生成器，右侧为挂有 `IgnoreTimeRewind` 的生成器。

## 预期结果

运行后按住 `Shift`：

1. 左侧普通生成器及其生成物应进入正常回溯/冻结链路
2. 右侧 IgnoreTimeRewind 生成器应继续运行
3. 右侧生成出的敌人、云平台、炮弹也应继续运行
4. 右侧生成物应显示 IgnoreTimeRewind 视觉高亮

## 重建方式

菜单：

`Tools/KC031/Build Or Rebuild IgnoreTimeRewind Generated Object Inheritance Scene`
