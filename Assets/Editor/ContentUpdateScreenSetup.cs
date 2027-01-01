using System.Collections.Generic;
using System.IO;
using TMPro;
using UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// 更新画面 / Builds the ContentUpdateScreen prefab: the login screen's own background, a status line over a
// thin bar along the bottom, one dialog with one button, and the "Quit game?" that Back opens.
//
// 找到就不动 / Find-or-create throughout, like LoadingScreenSetup: a node that exists keeps its place and
// style, and only what is missing is added and wired. Reset Update Screen To Default starts over.
public static class ContentUpdateScreenSetup
{
    private const string PrefabPath = "Assets/Arknights/Resources/" + ContentUpdateScreen.ResourcePath + ".prefab";
    private const string BackgroundPath = "Assets/Art/UI/Persona/BG_Promuse_Login.png";
    private const string ShadePath = "Assets/Arknights/Resources/UI/T_LoadingShade.png";

    // Over the scene's own camera and under nothing: no other canvas exists yet.
    private const int SortingOrder = 31000;

    private static readonly Color Backdrop = new Color(0.024f, 0.047f, 0.133f, 1f);
    private static readonly Color Panel = new Color(0.024f, 0.047f, 0.133f, 0.97f);
    private static readonly Color Veil = new Color(0f, 0f, 0f, 0.6f);
    private static readonly Color Track = new Color(1f, 1f, 1f, 0.2f);
    private static readonly Color Cyan = new Color(0.424f, 0.957f, 1f, 1f);
    private static readonly Color Crimson = new Color(0.902f, 0.031f, 0.231f, 1f);
    private static readonly Color Slate = new Color(0.32f, 0.36f, 0.46f, 1f);
    private static readonly Color Caption = new Color(1f, 1f, 1f, 0.75f);

    [MenuItem("Arknights/Content/Build Update Screen", false, 20)]
    public static void Build()
    {
        if (Application.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }
        Run(false);
    }

    [MenuItem("Arknights/Content/Reset Update Screen To Default", false, 21)]
    public static void ResetToDefault()
    {
        if (Application.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }
        Run(true);
    }

    private static void Run(bool reset)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
        if (reset && AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null) AssetDatabase.DeleteAsset(PrefabPath);

        bool fresh = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null;
        GameObject root = fresh ? new GameObject(nameof(ContentUpdateScreen), typeof(RectTransform)) : PrefabUtility.LoadPrefabContents(PrefabPath);
        var made = new List<string>();
        int wired;

        try
        {
            Layout(root, made);
            wired = Wire(root);
            if (fresh || made.Count > 0 || wired > 0) PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            if (fresh) Object.DestroyImmediate(root);
            else PrefabUtility.UnloadPrefabContents(root);
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[ContentUpdateScreenSetup] {(reset ? "Reset" : fresh ? "Created" : "Checked")} {PrefabPath}: " +
                  (made.Count > 0 ? $"added {string.Join(", ", made)}" : "every node already there") + $", {wired} field(s) wired.");
    }

    private static void Layout(GameObject root, List<string> made)
    {
        if (root.GetComponent<Canvas>() == null)
        {
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;

            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<ContentUpdateScreen>();
            made.Add("Canvas");
        }

        Transform t = root.transform;

        Child(t, "Backdrop", made, rect => { Stretch(rect); Fill(rect, Backdrop, true); });

        Child(t, "Background", made, rect =>
        {
            rect.sizeDelta = new Vector2(1920, 1080);
            UnityEngine.UI.Image image = Fill(rect, Color.white, false);
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BackgroundPath);

            AspectRatioFitter fit = rect.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = image.sprite != null ? image.sprite.rect.width / image.sprite.rect.height : 16f / 9f;
        });

        Child(t, "Shade", made, rect =>
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, 0.45f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image image = Fill(rect, Color.black, false);
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(ShadePath);
        });

        Child(t, "Status", made, rect =>
        {
            Bottom(rect, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(120f, 132f), new Vector2(1000f, 60f));
            Text(rect, "Checking for updates...", 40f, Color.white, TextAlignmentOptions.BottomLeft).fontStyle = FontStyles.Bold;
        });

        Child(t, "Detail", made, rect =>
        {
            Bottom(rect, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(120f, 56f), new Vector2(1200f, 40f));
            Text(rect, "", 26f, Caption, TextAlignmentOptions.BottomLeft);
        });

        Child(t, "Percent", made, rect =>
        {
            Bottom(rect, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-120f, 132f), new Vector2(300f, 60f));
            Text(rect, "", 40f, Cyan, TextAlignmentOptions.BottomRight).fontStyle = FontStyles.Bold;
        });

        RectTransform bar = Child(t, "Bar", made, rect =>
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.offsetMin = new Vector2(120f, 108f);
            rect.offsetMax = new Vector2(-120f, 114f);
            Fill(rect, Track, false);
        });

        Child(bar, "Fill", made, rect =>
        {
            // The right anchor is the progress, driven at runtime.
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(0f, 1f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Fill(rect, Cyan, false);
        });

        RectTransform dialog = Dialog(t, "Dialog", made);
        Button(dialog, "Button", "Retry", new Vector2(0f, 48f), Crimson, made);

        RectTransform quit = Dialog(t, "Quit", made);
        Button(quit, "Yes", "Quit", new Vector2(-190f, 48f), Crimson, made);
        Button(quit, "No", "Cancel", new Vector2(190f, 48f), Slate, made);
        TextMeshProUGUI question = quit.Find("Message").GetComponent<TextMeshProUGUI>();
        if (string.IsNullOrEmpty(question.text)) question.text = "Quit game?";
    }

    /// <summary>A veil over everything, and a panel on it with a message. Returns the panel.</summary>
    private static RectTransform Dialog(Transform root, string name, List<string> made)
    {
        RectTransform veil = Child(root, name, made, rect => { Stretch(rect); Fill(rect, Veil, true); });

        RectTransform panel = Child(veil, "Panel", made, rect =>
        {
            rect.sizeDelta = new Vector2(980f, 420f);
            Fill(rect, Panel, true);
        });

        Child(panel, "Edge", made, rect =>
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(0f, -6f);
            rect.offsetMax = Vector2.zero;
            Fill(rect, Cyan, false);
        });

        Child(panel, "Message", made, rect =>
        {
            Stretch(rect);
            rect.offsetMin = new Vector2(70f, 160f);
            rect.offsetMax = new Vector2(-70f, -50f);
            TextMeshProUGUI text = Text(rect, "", 34f, Color.white, TextAlignmentOptions.Center);
            text.textWrappingMode = TextWrappingModes.Normal;

            // 服务器写的 / Part of it can be the server's own words: shown as they are, not as markup.
            text.richText = false;
        });

        return panel;
    }

    private static void Button(RectTransform panel, string name, string label, Vector2 at, Color color, List<string> made)
    {
        RectTransform button = Child(panel, name, made, rect =>
        {
            Bottom(rect, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), at, new Vector2(320f, 84f));
            rect.gameObject.AddComponent<UnityEngine.UI.Button>().targetGraphic = Fill(rect, color, true);
        });

        Child(button, "Label", made, rect =>
        {
            Stretch(rect);
            Text(rect, label, 34f, Color.white, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;
        });
    }

    /// <summary>Fills only the fields still empty, so a hand-rewired field is never overwritten.</summary>
    private static int Wire(GameObject root)
    {
        ContentUpdateScreen screen = root.GetComponent<ContentUpdateScreen>();
        Transform t = root.transform;
        int wired = 0;

        void Set<T>(ref T field, string path) where T : Component
        {
            if (field != null) return;
            field = t.Find(path).GetComponent<T>();
            wired++;
        }

        void SetObject(ref GameObject field, string path)
        {
            if (field != null) return;
            field = t.Find(path).gameObject;
            wired++;
        }

        Set(ref screen.status, "Status");
        Set(ref screen.detail, "Detail");
        Set(ref screen.percent, "Percent");
        SetObject(ref screen.bar, "Bar");
        Set(ref screen.barFill, "Bar/Fill");
        SetObject(ref screen.dialog, "Dialog");
        Set(ref screen.dialogText, "Dialog/Panel/Message");
        Set(ref screen.dialogButton, "Dialog/Panel/Button");
        Set(ref screen.dialogLabel, "Dialog/Panel/Button/Label");
        SetObject(ref screen.quit, "Quit");
        Set(ref screen.quitYes, "Quit/Panel/Yes");
        Set(ref screen.quitNo, "Quit/Panel/No");

        if (wired > 0) EditorUtility.SetDirty(screen);
        return wired;
    }

    // ------------------------------------------------------------------ helpers

    private static RectTransform Child(Transform parent, string name, List<string> made, System.Action<RectTransform> style)
    {
        Transform found = parent.Find(name);
        if (found != null) return (RectTransform)found;

        RectTransform rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        style(rect);
        made.Add(name);
        return rect;
    }

    private static UnityEngine.UI.Image Fill(RectTransform rect, Color color, bool blocks)
    {
        UnityEngine.UI.Image image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
        image.color = color;
        image.raycastTarget = blocks;
        return image;
    }

    private static TextMeshProUGUI Text(RectTransform rect, string value, float size, Color color, TextAlignmentOptions align)
    {
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (TMP_Settings.defaultFontAsset != null) text.font = TMP_Settings.defaultFontAsset;
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = align;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static void Bottom(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }
}
