using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace BlackRussia.EditorTools
{
    // Один контроллер на всех персонажей Kenney: параметр Speed плавно смешивает idle, walk и sprint.
    // Клипы берутся из character-male-a.fbx, у всех персонажей одинаковый скелет.
    public static class CharacterSetup
    {
        const string Source = "Assets/Resources/Kenney/Characters/character-male-a.fbx";
        const string Path = "Assets/Resources/Kenney/Characters/CharacterAnimator.controller";

        [MenuItem("Black Russia/Создать аниматор персонажей")]
        public static void Ensure()
        {
            AnimationClip Clip(string name)
            {
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Source))
                    if (o is AnimationClip c && c.name == name) return c;
                return null;
            }

            var idle = Clip("idle"); var walk = Clip("walk"); var sprint = Clip("sprint");
            if (idle == null || walk == null || sprint == null)
            {
                Debug.LogError("[CharacterSetup] нет клипов idle/walk/sprint в " + Source);
                return;
            }

            AssetDatabase.DeleteAsset(Path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(Path);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);

            var tree = new BlendTree { name = "Move", blendType = BlendTreeType.Simple1D, blendParameter = "Speed", useAutomaticThresholds = false };
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 1.4f);
            tree.AddChild(sprint, 6f);
            AssetDatabase.AddObjectToAsset(tree, ctrl);

            var state = ctrl.layers[0].stateMachine.AddState("Move");
            state.motion = tree;
            ctrl.layers[0].stateMachine.defaultState = state;
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log("[CharacterSetup] контроллер создан: " + Path);
        }
    }
}
