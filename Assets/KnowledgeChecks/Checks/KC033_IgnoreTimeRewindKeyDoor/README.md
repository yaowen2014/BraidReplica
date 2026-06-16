# KC033 IgnoreTimeRewind Key Door

## 目标

验证 `KeyPickup` 与 `KeyDoor` 在 `IgnoreTimeRewind` 语义下的表现。

## 场景路径

`Assets/KnowledgeChecks/Checks/KC033_IgnoreTimeRewindKeyDoor/Scenes/KC033_IgnoreTimeRewindKeyDoor.unity`

## 场景内容

场景从左到右依次包含：

1. `Key_Normal`
2. `Door_Normal`
3. `Key_IgnoreTimeRewind`
4. `Door_IgnoreTimeRewind`

其中：

1. `Door_Normal` 会在实例层移除 prefab 自带的 `IgnoreTimeRewind`
2. `Door_IgnoreTimeRewind` 保留 prefab 自带的 `IgnoreTimeRewind`
3. `Key_Normal` 保持原样
4. `Key_IgnoreTimeRewind` 会在实例层补上 `IgnoreTimeRewind`

## 预期验证点

1. 普通 key / door 进入普通回溯链路
2. IgnoreTimeRewind key / door 在回溯期间按 IgnoreTimeRewind 语义继续工作
3. 两组对象的拾取、消耗和开门结果在时间回溯期间可直观看到差异

## 重建方式

菜单：

`Tools/KC033/Build Or Rebuild IgnoreTimeRewind Key Door Scene`
