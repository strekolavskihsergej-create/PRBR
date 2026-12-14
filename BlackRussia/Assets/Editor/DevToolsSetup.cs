using System;
using Tayx.Graphy;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace BlackRussia.EditorTools
{
    /// <summary>
    /// Собирает префабы-варианты Graphy и In-game Debug Console в Assets/Resources/DevTools с настройками под телефон:
    /// счётчик только текстом (FPS и память), над интерфейсом игры и не ловит касания; консоль сворачивается в маленькую кнопку.
    /// Запускается из меню Black Russia ▸ Dev tools ▸ Rebuild prefabs, безопасно запускать повторно.
    /// </summary>
    public static class DevToolsSetup
    {
        const string Dir = "Assets/Resources/DevTools";
        const string GraphySource = "Packages/com.tayx.graphy/Prefab/[Graphy].prefab";
        const string ConsoleSource = "Packages/com.yasirkula.ingamedebugconsole/Plugins/IngameDebugConsole/IngameDebugConsole.prefab";

        [MenuItem("Black Russia/Dev tools/Rebuild prefabs")]
        public static void Rebuild()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Resources", "DevTools");
            Variant(GraphySource, Dir + "/Graphy.prefab", ConfigureGraphy);
            Variant(ConsoleSource, Dir + "/DebugConsole.prefab", ConfigureConsole);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[DevTools] префабы Graphy и консоли собраны в " + Dir);
        }

        static void Variant(string source, string target, Action<GameObject> configure)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(source);
            if (src == null) { Debug.LogError("[DevTools] не найден префаб " + source); return; }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(src);
            try
            {
                configure(instance);
                PrefabUtility.SaveAsPrefabAsset(instance, target); // экземпляр префаба сохраняется как вариант исходного
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        static void ConfigureGraphy(GameObject go)
        {
            var manager = go.GetComponentInChildren<GraphyManager>(true);
            if (manager == null) { Debug.LogError("[DevTools] в префабе Graphy нет GraphyManager"); return; }
            var so = new SerializedObject(manager);
            SetEnum(so, "m_graphyMode", (int)GraphyManager.Mode.FULL);
            SetEnum(so, "m_fpsModuleState", (int)GraphyManager.ModuleState.TEXT);
            SetEnum(so, "m_ramModuleState", (int)GraphyManager.ModuleState.TEXT);
            SetEnum(so, "m_audioModuleState", (int)GraphyManager.ModuleState.OFF);
            SetEnum(so, "m_advancedModuleState", (int)GraphyManager.ModuleState.OFF);
            SetEnum(so, "m_graphModulePosition", (int)GraphyManager.ModulePosition.BOTTOM_LEFT); // справа вверху кнопки «Профиль» и «Карта»
            var scale = so.FindProperty("m_uiScale");
            if (scale != null) scale.floatValue = 1.2f;
            so.ApplyModifiedPropertiesWithoutUndo();

            foreach (var canvas in go.GetComponentsInChildren<Canvas>(true))
                if (canvas.isRootCanvas) canvas.sortingOrder = 900; // над интерфейсом игры
            foreach (var graphic in go.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false; // счётчик не перехватывает касания
        }

        static void ConfigureConsole(GameObject go)
        {
            foreach (var canvas in go.GetComponentsInChildren<Canvas>(true))
                if (canvas.isRootCanvas) canvas.sortingOrder = 1000;
            var manager = go.GetComponentInChildren<IngameDebugConsole.DebugLogManager>(true);
            if (manager == null) { Debug.LogError("[DevTools] в префабе консоли нет DebugLogManager"); return; }
            var so = new SerializedObject(manager);
            SetBool(so, "startMinimized", true);
            SetBool(so, "popupAvoidsScreenCutout", true); // кнопка не прячется под вырезом экрана
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetEnum(SerializedObject so, string name, int index)
        {
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogWarning("[DevTools] нет поля " + name); return; }
            p.enumValueIndex = index;
        }

        static void SetBool(SerializedObject so, string name, bool value)
        {
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogWarning("[DevTools] нет поля " + name); return; }
            p.boolValue = value;
        }
    }
}
