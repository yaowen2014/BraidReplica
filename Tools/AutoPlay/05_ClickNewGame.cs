// Click "开始新冒险" on SaveSlotSelectionUI (UI Toolkit)
var ui = UnityEngine.Object.FindFirstObjectByType<ZombieCrisis.UI.SaveSlotSelectionUI>();
ui.GetType().GetMethod("OnNewGameClicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Invoke(ui, null);
"OnNewGameClicked invoked"
