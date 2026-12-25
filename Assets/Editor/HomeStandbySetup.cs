using UI;
using UnityEditor;
using UnityEngine;

// Stands the assistant's splash on the Home screen: one StandbyOperator node inside move1, the far
// plane, so the figure drifts with the backdrop's parallax instead of sitting on the glass in front of
// it. Find-or-create, so re-running never moves a node you have already placed - use Reset Standby
// Operator To Default for that.
//
// 像抽卡游戏的主页 / Sized the way a gacha game's home screen stands its character: the node is taller
// than the screen and its bottom edge is below the screen's, so the splash's head sits near the top and
// its legs run off the bottom. SplashFrame (Figure) fits the whole figure to the node's height; the
// screen shows the upper part of it.
//
// The node holds no art - only who to show (HomeStandby.operatorId) - so the tracked prefab stays valid
// on a clone that has no local art; such a clone shows the tracked placeholder splash.
//
// Edits HomeUI.prefab in place. Do not run Arknights/Placeholders/Generate Bootstrap Assets to
// "fix" Home: it rebuilds the prefab from nothing and drops this node, the three OpenUIButtons and
// every other hand-made change with it. Run this tool again afterwards if that ever happens.
public static class HomeStandbySetup
{
    private const string PrefabPath = "Assets/Arknights/Resources/Prefab/UI/HomeUI.prefab";
    private const string BackdropName = "move1";
    private const string NodeName = "StandbyOperator";

    // Bottom-middle of the node, in move1's space (its centre is the screen's; the screen runs from
    // -540 to +540). Figure mode centres a figure 95% of the node's height in it, so the head is at
    // about bottom + 0.975 x height: here about +470, 70 px under the top edge, and the screen cuts the
    // figure around mid-thigh.
    private static readonly Vector2 DefaultPosition = new Vector2(-250f, -1190f);

    private static readonly Vector2 DefaultSize = new Vector2(1000f, 1700f);

    [MenuItem("Arknights/Home/Place Standby Operator", false, 40)]
    public static void Place()
    {
        Apply(false);
    }

    [MenuItem("Arknights/Home/Reset Standby Operator To Default", false, 41)]
    public static void ResetToDefault()
    {
        Apply(true);
    }

    private static void Apply(bool reset)
    {
        if (Application.isPlaying)
        {
            Debug.LogError("Exit Play Mode first.");
            return;
        }

        GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Transform backdrop = contents.transform.Find(BackdropName);
            if (backdrop == null)
            {
                Debug.LogError($"[HomeStandbySetup] HomeUI has no '{BackdropName}' to stand in front of.");
                return;
            }

            Transform existing = backdrop.Find(NodeName);
            bool created = existing == null;

            GameObject node = created ? new GameObject(NodeName, typeof(RectTransform)) : existing.gameObject;
            if (created)
            {
                node.transform.SetParent(backdrop, false);
                node.transform.SetAsLastSibling();
            }

            bool settle = created || reset;

            RectTransform rect = (RectTransform)node.transform;
            if (settle)
            {
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0f);
                rect.anchoredPosition = DefaultPosition;
                rect.sizeDelta = DefaultSize;
                rect.localScale = Vector3.one;
            }

            // 不再是点击区 / The node used to carry a transparent Image as the rig's tap area. The splash
            // takes no taps, and at this size a transparent Image - still a raycast target - would sit
            // under half the screen. Removed, whatever it was set to: it has no job left.
            UnityEngine.UI.Image tapArea = node.GetComponent<UnityEngine.UI.Image>();
            bool removedTapArea = tapArea != null;
            if (removedTapArea)
            {
                Object.DestroyImmediate(tapArea, true);
                CanvasRenderer leftover = node.GetComponent<CanvasRenderer>();
                if (leftover != null) Object.DestroyImmediate(leftover, true);
            }

            HomeStandby standby = node.GetComponent<HomeStandby>();
            if (standby == null) standby = node.AddComponent<HomeStandby>();
            if (settle) standby.operatorId = "AMIYA";

            PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);

            Debug.Log($"[HomeStandbySetup] {(created ? "Created" : reset ? "Reset" : "Kept")} {NodeName} in {BackdropName} of HomeUI " +
                      $"at {rect.anchoredPosition}, frame {rect.sizeDelta}, operator '{standby.operatorId}'" +
                      (removedTapArea ? "; removed the old rig's tap area" : "") + ". " +
                      "Drag it in the prefab to move it; re-running this tool will not.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }
}
