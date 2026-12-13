using UnityEditor;
using UnityEngine;

namespace UI.Motion.Editor
{
    public sealed class UiMotionMenu
    {
        [MenuItem("Ared/UI Motion/Add Motion to Current Screen")]
        private static void AddScreenMotion()
        {
            new UiMotionMenu().Add<UiScreenMotion>("Screen Motion");
        }

        [MenuItem("Ared/UI Motion/Add Motion to Current Element")]
        private static void AddElementMotion()
        {
            new UiMotionMenu().Add<UiElementMotion>("Element Motion");
        }

        private void Add<T>(string label) where T : Component
        {
            GameObject[] selected = Selection.gameObjects;
            if (selected == null || selected.Length == 0)
            {
                EditorUtility.DisplayDialog("UI Motion", "Select a UI object first.", "OK");
                return;
            }

            int added = 0;
            foreach (GameObject gameObject in selected)
            {
                if (gameObject == null || gameObject.GetComponent<RectTransform>() == null)
                    continue;
                if (gameObject.GetComponent<T>() != null)
                    continue;

                Undo.AddComponent<T>(gameObject);
                added++;
            }

            if (added == 0)
                EditorUtility.DisplayDialog("UI Motion", "Select a UI object that does not already have " + label + ".", "OK");
        }
    }
}
