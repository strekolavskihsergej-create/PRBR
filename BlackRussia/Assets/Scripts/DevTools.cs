using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Рабочие накладки для замеров: счётчик FPS и памяти (Graphy, MIT) и консоль с ошибками прямо в игре (In-game Debug Console, MIT).
    /// Включаются только в Development-сборке и в редакторе: в обычной сборке <see cref="Spawn"/> ничего не делает.
    /// Префабы лежат в Resources/DevTools, их собирает <c>BlackRussia.EditorTools.DevToolsSetup</c> (меню Black Russia ▸ Dev tools).
    /// </summary>
    public static class DevTools
    {
        static readonly string[] Prefabs = { "DevTools/Graphy", "DevTools/DebugConsole" };

        public static void Spawn()
        {
            if (!Debug.isDebugBuild) return;
            foreach (var path in Prefabs)
            {
                var prefab = Resources.Load<GameObject>(path);
                if (prefab == null) { Debug.LogWarning($"[DevTools] нет префаба {path}: запустите Black Russia ▸ Dev tools ▸ Rebuild prefabs"); continue; }
                Object.Instantiate(prefab).name = prefab.name;
            }
        }
    }
}
