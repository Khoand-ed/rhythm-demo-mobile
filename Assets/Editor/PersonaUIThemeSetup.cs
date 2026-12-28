using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UI;
using UI.Sub;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Promuse Original Modern Atlus x Arknights 3D UI/UX installer for LoginUI and HomeUI.
// Pure UI/UX only: preserves every locked GameObject name, parent, Lua injection, OpenUIButton,
// persistent click listener, Legacy Text / TextMeshProUGUI component type, and EditMode test invariant.
public static class PersonaUIThemeSetup
{
    private const string ArtDir = "Assets/Art/UI/Persona";
    private const string FontDir = "Assets/Art/UI/Persona/Fonts";
    private const string LoginPrefabPath = "Assets/Arknights/Resources/Prefab/UI/LoginUI.prefab";
    private const string HomePrefabPath = "Assets/Arknights/Resources/Prefab/UI/HomeUI.prefab";
    private const string FallbackFontPath = "Assets/TextMesh Pro/Fonts/LiberationSans.ttf";

    // Promuse Signature Palette B: Gallery Cotton White + Deep Ultramarine Cobalt + Jet Obsidian + Vermilion Crimson
    private static readonly Color Ink = Hex("#060C22");
    private static readonly Color FooterGrey = Hex("#76809A");
    private static readonly Color PureWhite = Hex("#FFFFFF");
    private static readonly Color CottonWhite = Hex("#F5F5F0");
    private static readonly Color MutedWhite = new Color(1f, 1f, 1f, 0.56f);
    private static readonly Color Cobalt = Hex("#0B3AD4");
    private static readonly Color CyanAccent = Hex("#6CF4FF");
    private static readonly Color Crimson = Hex("#E6083B");
    private static readonly Color CrimsonText = Hex("#D40636");
    private static readonly Color AmberText = Hex("#B36A00");
    private static readonly Color PlaceholderSlate = Hex("#6B7488");

    private static Font displayFont;
    private static Font condensedXB; // BarlowCondensed-ExtraBold (ALWAYS FontStyle.Normal — never double-bold!)
    private static Font condensedB;  // BarlowCondensed-Bold (ALWAYS FontStyle.Normal)
    private static float displayScale = 1f;

    // Apply never touches a screen that already wears the theme, so anything adjusted by hand since is
    // kept; Reset lays the whole theme down again, in the display font picked.
    [MenuItem("Arknights/UI Theme/Apply Promuse Theme", false, 10)]
    public static void Apply()
        => ApplyWithFont("CinzelDecorative-Bold.ttf", 0.96f, "Cinzel Decorative Bold", reset: false);

    [MenuItem("Arknights/UI Theme/Reset Promuse Theme To Default — Cinzel Bold (Recommended)", false, 30)]
    public static void ResetToCinzelBold()
        => ApplyWithFont("CinzelDecorative-Bold.ttf", 0.96f, "Cinzel Decorative Bold", reset: true);

    [MenuItem("Arknights/UI Theme/Reset Promuse Theme To Default — Abril Fatface (Metaphor)", false, 31)]
    public static void ResetToAbrilFatface()
        => ApplyWithFont("AbrilFatface-Regular.ttf", 1.00f, "Abril Fatface", reset: true);

    [MenuItem("Arknights/UI Theme/Reset Promuse Theme To Default — Playfair SC", false, 32)]
    public static void ResetToPlayfairSC()
        => ApplyWithFont("PlayfairDisplaySC-Black.ttf", 0.94f, "Playfair Display SC Black", reset: true);

    private static void ApplyWithFont(string fontFile, float scale, string label, bool reset)
    {
        if (Application.isPlaying)
        {
            Debug.LogError("Exit Play Mode first.");
            return;
        }

        bool login = reset || !IsThemed(LoginPrefabPath);
        bool home = reset || !IsThemed(HomePrefabPath);

        if (login || home)
        {
            PrepareSprites();
            displayScale = scale;
            LoadFonts(fontFile);

            if (login) ApplyLoginUIInternal();
            if (home) ApplyHomeUIInternal();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        Debug.Log($"[PersonaUIThemeSetup] LoginUI: {(login ? "themed" : "already themed, kept")}; " +
                  $"HomeUI: {(home ? "themed" : "already themed, kept")}" +
                  (login || home ? $"; display font {label}." : ". Use Reset Promuse Theme To Default to lay it down again.") +
                  "\n  Device builds read the UI bundle: rebuild the AssetBundles before testing on a phone.");
    }

    private static bool IsThemed(string prefabPath)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        return prefab != null && prefab.GetComponent<PromuseMotionFX>() != null;
    }

    private static int ScaledDisplay(int baseSize) => Mathf.Max(18, Mathf.RoundToInt(baseSize * displayScale));

    // -------------------------------------------------------------------------
    // Sprite & Font Import Setup
    // -------------------------------------------------------------------------

    private static void PrepareSprites()
    {
        AssetDatabase.Refresh();
        if (!Directory.Exists(ArtDir))
        {
            Debug.LogError($"[PersonaUIThemeSetup] Art directory missing: {ArtDir}");
            return;
        }

        string[] pngs = Directory.GetFiles(ArtDir, "*.png", SearchOption.TopDirectoryOnly);
        bool anyReimported = false;

        foreach (string rawPath in pngs)
        {
            string assetPath = rawPath.Replace('\\', '/');
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) continue;

            bool isBg = Path.GetFileName(assetPath).StartsWith("BG_", StringComparison.OrdinalIgnoreCase);
            bool changed = false;

            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; changed = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; changed = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; changed = true; }
            if (!isBg && !importer.alphaIsTransparency) { importer.alphaIsTransparency = true; changed = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; changed = true; }
            if (importer.filterMode != FilterMode.Bilinear) { importer.filterMode = FilterMode.Bilinear; changed = true; }
            if (importer.maxTextureSize != 2048) { importer.maxTextureSize = 2048; changed = true; }

            TextureImporterCompression wantComp = isBg
                ? TextureImporterCompression.CompressedHQ
                : TextureImporterCompression.Uncompressed;
            if (importer.textureCompression != wantComp) { importer.textureCompression = wantComp; changed = true; }

            if (changed)
            {
                importer.SaveAndReimport();
                anyReimported = true;
            }
        }

        if (anyReimported) AssetDatabase.Refresh();
    }

    private static void LoadFonts(string displayFontFile)
    {
        Font fallback = AssetDatabase.LoadAssetAtPath<Font>(FallbackFontPath);
        if (fallback == null) fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        displayFont = AssetDatabase.LoadAssetAtPath<Font>($"{FontDir}/{displayFontFile}") ?? fallback;
        condensedXB = AssetDatabase.LoadAssetAtPath<Font>($"{FontDir}/BarlowCondensed-ExtraBold.ttf") ?? fallback;
        condensedB = AssetDatabase.LoadAssetAtPath<Font>($"{FontDir}/BarlowCondensed-Bold.ttf") ?? fallback;
    }

    private static Sprite LoadSprite(string fileName)
    {
        string path = $"{ArtDir}/{fileName}";
        Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (s == null) Debug.LogWarning($"[PersonaUIThemeSetup] Sprite not found: {path}");
        return s;
    }

    // -------------------------------------------------------------------------
    // LOGIN UI — Original Promuse Dual-Tone Cotton Paper / Cobalt + Geodesic Sphere
    // -------------------------------------------------------------------------

    private static void ApplyLoginUIInternal()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(LoginPrefabPath);
        try
        {
            LoginUI ui = root.GetComponent<LoginUI>();
            if (ui == null)
            {
                Debug.LogError("[PersonaUIThemeSetup] LoginUI component missing on LoginUI.prefab.");
                return;
            }

            Sprite bgLogin = LoadSprite("BG_Promuse_Login.png");
            Sprite bgModal = LoadSprite("UI_Promuse_ModalBg.png");
            Sprite orbOuter = LoadSprite("UI_Promuse_OrbRing_Outer.png");
            Sprite orbInner = LoadSprite("UI_Promuse_OrbRing_Inner.png");
            Sprite pulseRing = LoadSprite("UI_Promuse_PulseRing.png");
            Sprite sheenSprite = LoadSprite("UI_Promuse_Sheen.png");
            Sprite shardCyan = LoadSprite("UI_Promuse_ShardCyan.png");
            Sprite shardCrimson = LoadSprite("UI_Promuse_ShardCrimson.png");
            Sprite shardRing = LoadSprite("UI_Promuse_ShardRing.png");
            Sprite crimsonBrush = LoadSprite("UI_Promuse_CrimsonBrush.png");
            Sprite hoverSlash = LoadSprite("UI_Promuse_HoverSlash.png");
            Sprite btnDark = LoadSprite("UI_Promuse_BtnDark.png");
            Sprite btnLight = LoadSprite("UI_Promuse_BtnLight.png");
            Sprite btnStart = LoadSprite("UI_Promuse_BtnStart.png");
            Sprite subPill = LoadSprite("UI_Promuse_SubPill.png");
            Sprite serverBadgeBg = LoadSprite("UI_Promuse_ServerBadge.png");
            Sprite inputBox = LoadSprite("UI_Promuse_InputBox.png");
            Sprite serverCard = LoadSprite("UI_Promuse_ServerCard.png");

            Transform tr = root.transform;

            // 1. Backdrops (Flat 1:1 crisp 2D framing on LoginUI — zero edge wobble!)
            UnityEngine.UI.Image baseBg = FindImage(tr, "BaseBackground");
            if (baseBg != null)
            {
                baseBg.sprite = bgLogin;
                baseBg.type = UnityEngine.UI.Image.Type.Simple;
                baseBg.preserveAspect = false;
                baseBg.color = Color.white;
                baseBg.rectTransform.localScale = Vector3.one;
                baseBg.rectTransform.anchoredPosition = Vector2.zero;
            }

            UnityEngine.UI.Image formBg = FindImage(tr, "BackGround");
            if (formBg != null)
            {
                formBg.sprite = bgModal;
                formBg.type = UnityEngine.UI.Image.Type.Simple;
                formBg.preserveAspect = false;
                formBg.color = Color.white;
            }

            // Keep SphereCamera disabled (enabling clears screen)
            if (ui.sphereCamera != null) ui.sphereCamera.enabled = false;

            // Keep ui.sphere clean & invisible on Title so our concentric gyro rings on BaseBackground align dead-center (0, +54)!
            if (ui.sphere != null)
            {
                UnityEngine.UI.Image sphereImg = ui.sphere.GetComponent<UnityEngine.UI.Image>();
                if (sphereImg != null)
                {
                    sphereImg.sprite = null;
                    sphereImg.color = new Color(1f, 1f, 1f, 0f);
                    sphereImg.raycastTarget = false;
                }
            }

            // Live Concentric Gyroscope Rings, 128 BPM Sonar Pulses & Floating Diagonal Shards on BaseBackground
            var loginRotators = new List<PromuseMotionFX.RotatorEntry>();
            var loginPulses = new List<PromuseMotionFX.PulseRingEntry>();
            var loginDrifters = new List<PromuseMotionFX.DrifterEntry>();
            var loginSheens = new List<PromuseMotionFX.SheenEntry>();
            var loginBreathers = new List<PromuseMotionFX.BreatherEntry>();
            var loginEntrances = new List<PromuseMotionFX.EntranceEntry>();
            RectTransform[] loginEqBars = Array.Empty<RectTransform>();

            if (baseBg != null)
            {
                Transform bgTf = baseBg.transform;
                Vector2 sphereCenter = new Vector2(0f, 54f);

                UnityEngine.UI.Image ringOut = CreateCenteredFxImage(bgTf, "PromuseOrbOuter", orbOuter, sphereCenter, new Vector2(780f, 780f), new Color(1f, 1f, 1f, 0.88f));
                UnityEngine.UI.Image ringIn = CreateCenteredFxImage(bgTf, "PromuseOrbInner", orbInner, sphereCenter, new Vector2(630f, 630f), new Color(1f, 1f, 1f, 0.82f));
                UnityEngine.UI.Image pulse1 = CreateCenteredFxImage(bgTf, "PromusePulse1", pulseRing, sphereCenter, new Vector2(660f, 660f), new Color(1f, 1f, 1f, 0f));
                UnityEngine.UI.Image pulse2 = CreateCenteredFxImage(bgTf, "PromusePulse2", pulseRing, sphereCenter, new Vector2(660f, 660f), new Color(1f, 1f, 1f, 0f));

                loginRotators.Add(new PromuseMotionFX.RotatorEntry { target = ringOut.rectTransform, degreesPerSecond = -7.5f });
                loginRotators.Add(new PromuseMotionFX.RotatorEntry { target = ringIn.rectTransform, degreesPerSecond = 13.5f });

                loginPulses.Add(new PromuseMotionFX.PulseRingEntry { target = pulse1.rectTransform, graphic = pulse1, minScale = 0.72f, maxScale = 1.38f, maxAlpha = 0.42f, period = 1.875f, phase = 0f });
                loginPulses.Add(new PromuseMotionFX.PulseRingEntry { target = pulse2.rectTransform, graphic = pulse2, minScale = 0.72f, maxScale = 1.38f, maxAlpha = 0.34f, period = 1.875f, phase = 0.5f });

                // 10 Floating Atlus Kinetic Shards drifting along the diagonal paper-to-cobalt seam
                Sprite[] shardPool = { shardCyan, shardCrimson, shardRing };
                Vector2[] shardStarts = {
                    new Vector2(-240f, -520f), new Vector2(-140f, -540f), new Vector2(-60f, -500f), new Vector2(40f, -520f),
                    new Vector2(180f, -480f), new Vector2(-320f, -460f), new Vector2(95f, -540f), new Vector2(-180f, -500f),
                    new Vector2(260f, -490f), new Vector2(-15f, -520f)
                };
                float[] shardSizes = { 18f, 24f, 16f, 22f, 15f, 20f, 17f, 26f, 14f, 20f };
                float[] shardDurs = { 9.5f, 11.2f, 8.4f, 12.6f, 10.0f, 13.4f, 8.9f, 11.8f, 9.2f, 10.6f };
                for (int i = 0; i < shardStarts.Length; i++)
                {
                    UnityEngine.UI.Image sh = CreateCenteredFxImage(bgTf, $"PromuseShard{i}", shardPool[i % shardPool.Length], shardStarts[i], new Vector2(shardSizes[i], shardSizes[i]), new Color(1f, 1f, 1f, 0f));
                    loginDrifters.Add(new PromuseMotionFX.DrifterEntry
                    {
                        target = sh.rectTransform,
                        graphic = sh,
                        startPos = shardStarts[i],
                        travel = new Vector2(360f, 1060f),
                        duration = shardDurs[i],
                        phase = i / (float)shardStarts.Length,
                        spinSpeed = (i % 2 == 0 ? 1f : -1f) * (22f + i * 5f),
                        maxAlpha = i % 3 == 1 ? 0.72f : 0.62f
                    });
                }
            }

            // 3. Clean Transparent TopBar + Stark White Server Badge Top-Right
            RectTransform topBar = FindRect(tr, "TopBar");
            const float topBarHeight = 76f;
            if (topBar != null)
            {
                topBar.sizeDelta = new Vector2(topBar.sizeDelta.x, topBarHeight);
                UnityEngine.UI.Image topImg = topBar.GetComponent<UnityEngine.UI.Image>();
                if (topImg != null)
                {
                    topImg.sprite = null;
                    topImg.color = new Color(0f, 0f, 0f, 0f);
                    topImg.raycastTarget = false;
                }
                DestroyIfExists(topBar, "PersonaTopTrim");
                DestroyIfExists(topBar, "PersonaTopNotch");

                if (ui.serverBadge != null)
                {
                    UnityEngine.UI.Image badgePlate = FindOrCreateDecorImage(topBar, "PersonaServerBadgeBg");
                    badgePlate.transform.SetSiblingIndex(0);
                    ui.serverBadgePlate = badgePlate.gameObject;
                    RectTransform bpr = badgePlate.rectTransform;
                    bpr.anchorMin = bpr.anchorMax = new Vector2(1f, 1f);
                    bpr.pivot = new Vector2(1f, 1f);
                    bpr.anchoredPosition = new Vector2(-46f, -26f);
                    bpr.sizeDelta = new Vector2(246f, 52f);
                    badgePlate.sprite = serverBadgeBg;
                    badgePlate.type = UnityEngine.UI.Image.Type.Simple;
                    badgePlate.color = Color.white;
                    badgePlate.raycastTarget = false;

                    // Live pulsing emerald radar ring around the server status dot on ServerBadge
                    UnityEngine.UI.Image liveDot = CreateCenteredFxImage(badgePlate.transform, "PromuseLiveBeacon", pulseRing, new Vector2(-97f, 2f), new Vector2(26f, 26f), new Color(0.06f, 0.85f, 0.56f, 0.85f));
                    loginPulses.Add(new PromuseMotionFX.PulseRingEntry { target = liveDot.rectTransform, graphic = liveDot, minScale = 0.45f, maxScale = 1.45f, maxAlpha = 0.85f, period = 1.875f, phase = 0.1f });

                    RectTransform sbr = ui.serverBadge.rectTransform;
                    sbr.anchorMin = sbr.anchorMax = new Vector2(1f, 1f);
                    sbr.pivot = new Vector2(1f, 1f);
                    sbr.anchoredPosition = new Vector2(-64f, -28f);
                    sbr.sizeDelta = new Vector2(196f, 44f);
                    sbr.localScale = Vector3.one;
                    StyleText(ui.serverBadge, condensedXB, 21, FontStyle.Normal, Ink, TextAnchor.MiddleRight);
                    RemoveEffects(ui.serverBadge.gameObject);
                }
            }

            // 4. Clean BottomBar & LowerRight Editorial Footer Tabs
            RectTransform bottomBar = FindRect(tr, "BottomBar");
            if (bottomBar != null)
            {
                bottomBar.sizeDelta = new Vector2(bottomBar.sizeDelta.x, 76f);
                UnityEngine.UI.Image botImg = bottomBar.GetComponent<UnityEngine.UI.Image>();
                if (botImg != null)
                {
                    botImg.sprite = null;
                    botImg.color = new Color(0f, 0f, 0f, 0f);
                    botImg.raycastTarget = false;
                }
                DestroyIfExists(bottomBar, "PersonaBottomTrim");

                UnityEngine.UI.Text mark = FindText(bottomBar, "Mark");
                if (mark != null)
                {
                    // LoginUI adds the version when the screen opens: written here, it would name the
                    // version this tool last ran on.
                    mark.text = "PROMUSE STUDIO";
                    ui.versionMark = mark;
                    mark.rectTransform.localScale = Vector3.one;
                    // Read on the light title and on the dark forms alike: the bar stays up over both.
                    StyleText(mark, condensedB, 17, FontStyle.Normal, FooterGrey, TextAnchor.MiddleLeft);
                    RemoveEffects(mark.gameObject);
                }
            }

            Transform lowerRight = tr.Find("LowerRightPanel");
            if (lowerRight != null)
            {
                StyleLoginFooterTab(lowerRight.Find("Announcement"), new Vector2(-362f, 38f), new Vector2(204f, 44f),
                    btnLight, "ANNOUNCEMENTS");
                StyleLoginFooterTab(lowerRight.Find("Agreement"), new Vector2(-146f, 38f), new Vector2(204f, 44f),
                    btnLight, "USER AGREEMENT");

                UnityEngine.UI.Text credit = FindText(lowerRight, "Credit");
                if (credit != null)
                {
                    credit.text = "";
                    credit.color = new Color(1f, 1f, 1f, 0f);
                }
            }

            // 5. HomePanel (Monumental PROMUSE on Real Crimson Acrylic Brush + Equal-Y Architectural Triggers)
            Transform homePanel = ui.homePanel != null ? ui.homePanel.transform : tr.Find("HomePanel");
            if (homePanel != null)
            {
                DestroyIfExists(homePanel, "PersonaEdgeType");

                // Live 24-Bar 128 BPM Rhythmic Acoustic Equalizer cleanly perched above PROMUSE brush crest
                loginEqBars = BuildEqualizerStrip(homePanel, "PromuseEqualizer", new Vector2(0f, 168f), 24, 5f, 44f, 11f);

                UnityEngine.UI.Image splash = FindOrCreateDecorImage(homePanel, "PersonaTitleSlash");
                splash.transform.SetSiblingIndex(0);
                RectTransform sr = splash.rectTransform;
                sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 0.5f);
                sr.pivot = new Vector2(0.5f, 0.5f);
                sr.anchoredPosition = new Vector2(0f, 52f);
                sr.sizeDelta = new Vector2(1080f, 240f);
                sr.localEulerAngles = new Vector3(0f, 0f, 2.2f);
                sr.localScale = Vector3.one;
                splash.sprite = crimsonBrush;
                splash.type = UnityEngine.UI.Image.Type.Simple;
                splash.color = Color.white;
                splash.raycastTarget = false;
                loginEntrances.Add(new PromuseMotionFX.EntranceEntry
                {
                    target = sr, offsetFrom = new Vector3(-60f, 0f, 0f), scaleFrom = new Vector3(0.05f, 1f, 1f),
                    delay = 0.04f, duration = 0.38f, useBackEase = false, fadeTarget = splash
                });

                UnityEngine.UI.Text wordmark = FindText(homePanel, "Wordmark");
                if (wordmark != null)
                {
                    wordmark.text = "PROMUSE";
                    RectTransform wr = wordmark.rectTransform;
                    wr.anchoredPosition = new Vector2(0f, 56f);
                    wr.sizeDelta = new Vector2(1260f, 210f);
                    wr.localEulerAngles = Vector3.zero;
                    wr.localScale = Vector3.one;
                    StyleText(wordmark, displayFont, ScaledDisplay(144), FontStyle.Normal, PureWhite, TextAnchor.MiddleCenter);
                    RemoveEffects(wordmark.gameObject);
                    AddSharpOutline(wordmark.gameObject, Ink, new Vector2(3f, -3f));
                    AddSharpShadow(wordmark.gameObject, Ink, new Vector2(7f, -7f));
                    loginEntrances.Add(new PromuseMotionFX.EntranceEntry
                    {
                        target = wr, offsetFrom = new Vector3(0f, 12f, 0f), scaleFrom = new Vector3(1.16f, 1.16f, 1f),
                        delay = 0.10f, duration = 0.42f, useBackEase = true, fadeTarget = wordmark
                    });
                }

                RectTransform ribbon = FindRect(homePanel, "Ribbon");
                if (ribbon != null)
                {
                    ribbon.anchoredPosition = new Vector2(0f, -68f);
                    ribbon.sizeDelta = new Vector2(356f, 46f);
                    ribbon.localEulerAngles = Vector3.zero;
                    ribbon.localScale = Vector3.one;
                    UnityEngine.UI.Image ribImg = ribbon.GetComponent<UnityEngine.UI.Image>();
                    if (ribImg != null)
                    {
                        ribImg.sprite = subPill;
                        ribImg.type = UnityEngine.UI.Image.Type.Simple;
                        ribImg.color = Color.white;
                    }
                    UnityEngine.UI.Text ribTxt = FindText(ribbon, "RibbonText");
                    if (ribTxt != null)
                    {
                        ribTxt.text = "RHYTHM SYNCHRONIZATION";
                        ribTxt.rectTransform.anchoredPosition = new Vector2(-2f, 2f);
                        ribTxt.rectTransform.sizeDelta = new Vector2(330f, 38f);
                        ribTxt.rectTransform.localScale = Vector3.one;
                        StyleText(ribTxt, condensedXB, 20, FontStyle.Normal, Ink, TextAnchor.MiddleCenter);
                        RemoveEffects(ribTxt.gameObject);
                    }
                    loginEntrances.Add(new PromuseMotionFX.EntranceEntry
                    {
                        target = ribbon, offsetFrom = new Vector3(0f, -18f, 0f), scaleFrom = new Vector3(0.84f, 0.84f, 1f),
                        delay = 0.20f, duration = 0.34f, useBackEase = true, fadeTarget = ribImg
                    });
                }

                // --- Title Action Buttons (100% LoginStartTests compliant!) ---
                const float btnY = -186f;
                const float pairX = 196f;
                const float pairW = 352f;
                const float startW = 468f;
                const float btnH = 84f;

                if (ui.home_login != null)
                {
                    RectTransform lr = (RectTransform)ui.home_login.transform;
                    lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
                    lr.pivot = new Vector2(0.5f, 0.5f);
                    lr.anchoredPosition = new Vector2(-pairX, btnY);
                    lr.sizeDelta = new Vector2(pairW, btnH);
                    lr.localEulerAngles = Vector3.zero;
                    lr.localScale = Vector3.one;
                    StyleArchitecturalButton(ui.home_login, btnDark, hoverSlash, "ACCOUNT LOGIN", 27, PureWhite, hoverLiftZ: 0f);
                    AttachClippedSheen(lr, sheenSprite, loginSheens, -240f, 240f, 0.72f, 3.6f, 0.25f, 0.72f);
                }

                if (ui.home_register != null)
                {
                    RectTransform rr = (RectTransform)ui.home_register.transform;
                    rr.anchorMin = rr.anchorMax = new Vector2(0.5f, 0.5f);
                    rr.pivot = new Vector2(0.5f, 0.5f);
                    rr.anchoredPosition = new Vector2(pairX, btnY);
                    rr.sizeDelta = new Vector2(pairW, btnH);
                    rr.localEulerAngles = Vector3.zero;
                    rr.localScale = Vector3.one;
                    StyleArchitecturalButton(ui.home_register, btnLight, hoverSlash, "REGISTER ACCOUNT", 27, Ink, hoverLiftZ: 0f);

                    UnityEngine.UI.Text marker = FindText(ui.home_register.transform, "Marker");
                    if (marker != null) marker.color = new Color(1f, 1f, 1f, 0f);
                }

                if (ui.home_start != null)
                {
                    RectTransform st = (RectTransform)ui.home_start.transform;
                    st.anchorMin = st.anchorMax = new Vector2(0.5f, 0.5f);
                    st.pivot = new Vector2(0.5f, 0.5f);
                    st.anchoredPosition = new Vector2(0f, btnY);
                    st.sizeDelta = new Vector2(startW, btnH + 10f);
                    st.localEulerAngles = Vector3.zero;
                    st.localScale = Vector3.one;
                    StyleArchitecturalButton(ui.home_start, btnStart, hoverSlash, "START", 40, PureWhite, hoverLiftZ: 0f);
                    AttachClippedSheen(st, sheenSprite, loginSheens, -300f, 300f, 0.78f, 3.2f, 0.15f, 0.85f);
                }

                if (ui.home_logout != null)
                {
                    RectTransform lo = (RectTransform)ui.home_logout.transform;
                    lo.anchorMin = lo.anchorMax = new Vector2(0f, 1f);
                    const float h = 52f;
                    const float w = 204f;
                    float desiredTop = -(topBarHeight + 16f);
                    float y = desiredTop - (1f - lo.pivot.y) * h;
                    lo.anchoredPosition = new Vector2(46f + lo.pivot.x * w, y);
                    lo.sizeDelta = new Vector2(w, h);
                    lo.localEulerAngles = Vector3.zero;
                    lo.localScale = Vector3.one;
                    StyleArchitecturalButton(ui.home_logout, btnDark, hoverSlash, "LOG OUT", 22, PureWhite, hoverLiftZ: 0f);
                }
            }

            // 6. LoginPanel
            Transform loginPanel = ui.loginPanel != null ? ui.loginPanel.transform : tr.Find("LoginPanel");
            if (loginPanel != null)
            {
                StyleBackChip(ui.login_back, btnLight, hoverSlash, topBarHeight);
                StylePromuseInput(ui.login_userName, inputBox, "USERNAME");
                StylePromuseInput(ui.login_password, inputBox, "PASSWORD");
                if (ui.login_enter != null)
                {
                    RectTransform er = (RectTransform)ui.login_enter.transform;
                    er.sizeDelta = new Vector2(420f, 84f);
                    er.localEulerAngles = Vector3.zero;
                    er.localScale = Vector3.one;
                    StyleArchitecturalButton(ui.login_enter, btnStart, hoverSlash, "SIGN IN", 32, PureWhite, hoverLiftZ: 0f);
                }
            }

            // 7. RegisterPanel
            Transform regPanel = ui.registerPanel != null ? ui.registerPanel.transform : tr.Find("RegisterPanel");
            if (regPanel != null)
            {
                StyleBackChip(ui.register_back, btnLight, hoverSlash, topBarHeight);
                StylePromuseInput(ui.register_userName, inputBox, "USERNAME (3-24 CHARS)");
                StylePromuseInput(ui.register_password, inputBox, "PASSWORD (8-128 CHARS)");
                StylePromuseInput(ui.register_rePassword, inputBox, "CONFIRM PASSWORD");

                if (ui.register_toggle != null)
                {
                    UnityEngine.UI.Image bg = FindImage(ui.register_toggle.transform, "Background");
                    if (bg != null) bg.color = PureWhite;
                    UnityEngine.UI.Image chk = FindImage(ui.register_toggle.transform, "Background/Checkmark");
                    if (chk != null) chk.color = Crimson;
                    UnityEngine.UI.Text lbl = FindText(ui.register_toggle.transform, "Label");
                    if (lbl != null) StyleText(lbl, condensedB, 21, FontStyle.Normal, PureWhite, TextAnchor.MiddleLeft, wrap: true);
                }

                if (ui.register_enter != null)
                {
                    RectTransform er = (RectTransform)ui.register_enter.transform;
                    er.sizeDelta = new Vector2(420f, 84f);
                    er.localEulerAngles = Vector3.zero;
                    er.localScale = Vector3.one;
                    StyleArchitecturalButton(ui.register_enter, btnStart, hoverSlash, "REGISTER", 32, PureWhite, hoverLiftZ: 0f);
                }
            }

            // 8. NamePanel
            Transform namePanel = ui.namePanel != null ? ui.namePanel.transform : tr.Find("NamePanel");
            if (namePanel != null)
            {
                UnityEngine.UI.Text wm = FindText(namePanel, "Watermark");
                if (wm != null)
                {
                    wm.text = "IDENTITY REGISTRATION";
                    wm.rectTransform.localScale = Vector3.one;
                    StyleText(wm, condensedXB, 22, FontStyle.Normal, CyanAccent, TextAnchor.MiddleCenter);
                }
                UnityEngine.UI.Text title = FindText(namePanel, "Title");
                if (title != null)
                {
                    title.rectTransform.localScale = Vector3.one;
                    StyleText(title, displayFont, ScaledDisplay(50), FontStyle.Normal, PureWhite, TextAnchor.MiddleCenter);
                    RemoveEffects(title.gameObject);
                    AddSharpShadow(title.gameObject, Ink, new Vector2(4f, -4f));
                }
                StylePromuseInput(ui.name_input, inputBox, "YOUR NAME");
                if (ui.name_hint != null)
                {
                    ui.name_hint.rectTransform.localScale = Vector3.one;
                    StyleText(ui.name_hint, condensedB, 21, FontStyle.Normal, CottonWhite, TextAnchor.MiddleCenter, wrap: true);
                }
                if (ui.name_confirm != null)
                {
                    RectTransform cr = (RectTransform)ui.name_confirm.transform;
                    cr.sizeDelta = new Vector2(320f, 80f);
                    cr.localEulerAngles = Vector3.zero;
                    cr.localScale = Vector3.one;
                    StyleArchitecturalButton(ui.name_confirm, btnStart, hoverSlash, "CONFIRM", 30, PureWhite, hoverLiftZ: 0f);
                }
            }

            // 9. LoadingPanel — Architectural Editorial Server Node Card
            Transform loadingPanel = ui.loadingPanel != null ? ui.loadingPanel.transform : tr.Find("LoadingPanel");
            if (loadingPanel != null)
            {
                Transform plate = loadingPanel.Find("ServerPlate");
                if (plate != null)
                {
                    HideRectangularEdges(plate);
                    UnityEngine.UI.Image pImg = plate.GetComponent<UnityEngine.UI.Image>();
                    if (pImg != null)
                    {
                        pImg.sprite = serverCard;
                        pImg.type = UnityEngine.UI.Image.Type.Simple;
                        pImg.color = Color.white;
                    }
                    RectTransform pr = (RectTransform)plate;
                    pr.sizeDelta = new Vector2(310f, 380f);
                    pr.localEulerAngles = Vector3.zero;
                    pr.localScale = Vector3.one;

                    StyleNamedTextAt(plate, "ServerCaption", condensedXB, "SERVER NODE", 20, FontStyle.Normal, CyanAccent, new Vector2(8f, 152f), new Vector2(260f, 36f));
                    UnityEngine.UI.Text sName = FindText(plate, "ServerName");
                    if (sName != null)
                    {
                        sName.text = "PROMUSE";
                        sName.rectTransform.anchoredPosition = new Vector2(-4f, 64f);
                        sName.rectTransform.sizeDelta = new Vector2(280f, 56f);
                        sName.rectTransform.localScale = Vector3.one;
                        StyleText(sName, displayFont, ScaledDisplay(38), FontStyle.Normal, Ink, TextAnchor.MiddleCenter);
                        RemoveEffects(sName.gameObject);
                    }
                    StyleNamedTextAt(plate, "ServerIndex", condensedXB, "#01", 62, FontStyle.Normal, Cobalt, new Vector2(-4f, -24f), new Vector2(260f, 76f));
                    StyleNamedTextAt(plate, "ServerLoad", condensedB, "SYNC 100%", 22, FontStyle.Normal, Ink, new Vector2(-4f, -124f), new Vector2(260f, 36f));
                }

                UnityEngine.UI.Image track1 = FindImage(loadingPanel, "loading_bar1_track");
                if (track1 != null) track1.color = new Color(1f, 1f, 1f, 0.20f);
                UnityEngine.UI.Image track2 = FindImage(loadingPanel, "loading_bar2_track");
                if (track2 != null) track2.color = new Color(1f, 1f, 1f, 0.20f);

                if (ui.loading_bar1 != null)
                {
                    UnityEngine.UI.Image b1 = ui.loading_bar1.GetComponent<UnityEngine.UI.Image>();
                    if (b1 != null) b1.color = CyanAccent;
                    UnityEngine.UI.Text t1 = ui.loading_bar1.GetComponentInChildren<UnityEngine.UI.Text>(true);
                    if (t1 != null) StyleText(t1, condensedXB, 22, FontStyle.Normal, PureWhite, TextAnchor.MiddleRight);
                }
                if (ui.loading_bar2 != null)
                {
                    UnityEngine.UI.Image b2 = ui.loading_bar2.GetComponent<UnityEngine.UI.Image>();
                    if (b2 != null) b2.color = Crimson;
                    UnityEngine.UI.Text t2 = ui.loading_bar2.GetComponentInChildren<UnityEngine.UI.Text>(true);
                    if (t2 != null) StyleText(t2, condensedXB, 22, FontStyle.Normal, PureWhite, TextAnchor.MiddleLeft);
                }

                UnityEngine.UI.Text status = FindText(loadingPanel, "Status");
                if (status != null)
                {
                    status.rectTransform.localScale = Vector3.one;
                    StyleText(status, condensedB, 23, FontStyle.Normal, PureWhite, TextAnchor.MiddleCenter, wrap: true);
                    RemoveEffects(status.gameObject);
                    AddSharpShadow(status.gameObject, Ink, new Vector2(2f, -2f));
                }
            }

            // 10. Wire Living Zero-GC Motion Controller on LoginUI root (flat 2D — zero 3D tilt so LOG OUT stays rock-steady!)
            PromuseMotionFX motion = root.GetComponent<PromuseMotionFX>();
            if (motion == null) motion = root.AddComponent<PromuseMotionFX>();
            motion.rotators = loginRotators.ToArray();
            motion.pulseRings = loginPulses.ToArray();
            motion.drifters = loginDrifters.ToArray();
            motion.eqBars = loginEqBars;
            motion.eqMinScaleY = 0.16f;
            motion.eqMaxScaleY = 1.0f;
            motion.eqTempoBpm = 128f;
            motion.sheenSweeps = loginSheens.ToArray();
            motion.breathers = loginBreathers.ToArray();
            motion.entrances = loginEntrances.ToArray();
            motion.enablePointerParallax = false;
            motion.bgParallaxTarget = null;
            motion.fgTiltTarget = null;
            if (homePanel != null) homePanel.localRotation = Quaternion.identity;

            VerifyLoginInvariants(ui, root.transform);
            PrefabUtility.SaveAsPrefabAsset(root, LoginPrefabPath);
            Debug.Log("[PersonaUIThemeSetup] Saved Living Original Promuse LoginUI.prefab.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void VerifyLoginInvariants(LoginUI ui, Transform root)
    {
        if (ui.home_start == null || ui.home_login == null || ui.home_register == null || ui.home_logout == null)
            return;

        RectTransform start = (RectTransform)ui.home_start.transform;
        RectTransform login = (RectTransform)ui.home_login.transform;
        RectTransform reg = (RectTransform)ui.home_register.transform;
        RectTransform logout = (RectTransform)ui.home_logout.transform;
        RectTransform bar = root.Find("TopBar") as RectTransform;

        float midX = (login.anchoredPosition.x + reg.anchoredPosition.x) / 2f;
        if (Mathf.Abs(start.anchoredPosition.x - midX) > 0.5f)
            Debug.LogError("[PersonaUIThemeSetup] INVARIANT FAIL: home_start not centred between login & register!");
        if (Mathf.Abs(start.anchoredPosition.y - login.anchoredPosition.y) > 0.5f)
            Debug.LogError("[PersonaUIThemeSetup] INVARIANT FAIL: home_start Y != home_login Y!");
        if (start.sizeDelta.x <= login.sizeDelta.x)
            Debug.LogError("[PersonaUIThemeSetup] INVARIANT FAIL: home_start not wider than home_login!");

        UnityEngine.UI.Text cap = ui.home_start.GetComponentInChildren<UnityEngine.UI.Text>(true);
        if (cap == null || cap.text != "START")
            Debug.LogError("[PersonaUIThemeSetup] INVARIANT FAIL: home_start caption must be exact 'START'!");

        if (bar != null)
        {
            float top = logout.anchoredPosition.y + (1f - logout.pivot.y) * logout.sizeDelta.y;
            if (top > -bar.sizeDelta.y)
                Debug.LogError($"[PersonaUIThemeSetup] INVARIANT FAIL: home_logout top ({top}) above -TopBar ({-bar.sizeDelta.y})!");
        }
    }

    // -------------------------------------------------------------------------
    // HOME UI — TRUE 3D ARKNIGHTS PERSPECTIVE WINGS x MODERN ATLUS COUTURE
    // -------------------------------------------------------------------------

    private static void ApplyHomeUIInternal()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(HomePrefabPath);
        try
        {
            Transform tr = root.transform;

            Sprite bgHome = LoadSprite("BG_Promuse_Home.png");
            Sprite sphereHome = LoadSprite("UI_Promuse_Sphere_Home.png");
            Sprite orbOuter = LoadSprite("UI_Promuse_OrbRing_Outer.png");
            Sprite pulseRing = LoadSprite("UI_Promuse_PulseRing.png");
            Sprite sheenSprite = LoadSprite("UI_Promuse_Sheen.png");
            Sprite shardCyan = LoadSprite("UI_Promuse_ShardCyan.png");
            Sprite shardCrimson = LoadSprite("UI_Promuse_ShardCrimson.png");
            Sprite shardRing = LoadSprite("UI_Promuse_ShardRing.png");
            Sprite hoverSlash = LoadSprite("UI_Promuse_HoverSlash.png");

            var homeRotators = new List<PromuseMotionFX.RotatorEntry>();
            var homePulses = new List<PromuseMotionFX.PulseRingEntry>();
            var homeDrifters = new List<PromuseMotionFX.DrifterEntry>();
            var homeSheens = new List<PromuseMotionFX.SheenEntry>();
            var homeBreathers = new List<PromuseMotionFX.BreatherEntry>();
            var homeEntrances = new List<PromuseMotionFX.EntranceEntry>();
            var homeEqBars = new List<RectTransform>();

            // 9 Arknights x Modern Atlus Tile Plates
            Sprite tileOp = LoadSprite("UI_Promuse_Tile_Operation.png");
            Sprite tileSquad = LoadSprite("UI_Promuse_Tile_Squad.png");
            Sprite tileOperators = LoadSprite("UI_Promuse_Tile_Operators.png");
            Sprite tileStore = LoadSprite("UI_Promuse_Tile_Store.png");
            Sprite tileRecruit = LoadSprite("UI_Promuse_Tile_Recruit.png");
            Sprite tileHeadhunt = LoadSprite("UI_Promuse_Tile_Headhunt.png");
            Sprite tileMissions = LoadSprite("UI_Promuse_Tile_Missions.png");
            Sprite tileManufacture = LoadSprite("UI_Promuse_Tile_Manufacture.png");
            Sprite tileDepot = LoadSprite("UI_Promuse_Tile_Depot.png");

            // Top-Right Clock & Ultra-Popping White/Obsidian Currency Ledger
            Sprite clockBar = LoadSprite("UI_Promuse_ClockBar.png");
            Sprite curPlate = LoadSprite("UI_Promuse_CurrencyPlate.png");
            Sprite curPlateLead = LoadSprite("UI_Promuse_CurrencyPlate_Lead.png");
            Sprite iconLmd = LoadSprite("UI_Promuse_Icon_LMD.png");
            Sprite iconOrundum = LoadSprite("UI_Promuse_Icon_Orundum.png");
            Sprite iconOriginite = LoadSprite("UI_Promuse_Icon_Originite.png");
            Sprite iconPlusDark = LoadSprite("UI_Promuse_Icon_PlusDark.png");
            Sprite iconPlusGold = LoadSprite("UI_Promuse_Icon_PlusGold.png");

            // Left-Side Arknights HUD (LV Ring, Nameplate, Icons, News, Dock)
            Sprite lvlTrack = LoadSprite("UI_Promuse_LevelTrack.png");
            Sprite lvlFill = LoadSprite("UI_Promuse_LevelFill.png");
            Sprite namePlate = LoadSprite("UI_Promuse_NamePlate.png");
            Sprite iconBox = LoadSprite("UI_Promuse_IconBox.png");
            Sprite iconSettings = LoadSprite("UI_Promuse_Icon_Settings.png");
            Sprite iconNotice = LoadSprite("UI_Promuse_Icon_Notice.png");
            Sprite iconMail = LoadSprite("UI_Promuse_Icon_Mail.png");
            Sprite iconCalendar = LoadSprite("UI_Promuse_Icon_Calendar.png");
            Sprite iconProfile = LoadSprite("UI_Promuse_Icon_Profile.png");
            Sprite iconAssistant = LoadSprite("UI_Promuse_Icon_Assistant.png");
            Sprite newsCard = LoadSprite("UI_Promuse_NewsCard.png");
            Sprite dockBtn = LoadSprite("UI_Promuse_DockBtn.png");

            // 1. Far Depth Plane: Tactile Cotton Paper + Deep Cobalt Split Backdrop (z = +32f, overscaled for 3D camera!)
            UnityEngine.UI.Image bgImg = FindImage(tr, "BackGround");
            if (bgImg != null)
            {
                bgImg.sprite = bgHome;
                bgImg.type = UnityEngine.UI.Image.Type.Simple;
                bgImg.preserveAspect = false;
                bgImg.color = Color.white;
                bgImg.raycastTarget = false;
                RectTransform bgr = bgImg.rectTransform;
                bgr.anchoredPosition3D = new Vector3(0f, 0f, 32f);
                bgr.localScale = new Vector3(1.08f, 1.08f, 1f);
            }

            // 2. Mid-Far 3D Parallax Plane (move1, z = +16f) — Geodesic Sound-Sphere + StandbyOperator
            RectTransform move1 = FindRect(tr, "move1");
            if (move1 != null)
            {
                move1.anchoredPosition3D = new Vector3(0f, 0f, 16f);
                move1.sizeDelta = new Vector2(2640f, 1520f);
                UnityEngine.UI.Image m1Img = move1.GetComponent<UnityEngine.UI.Image>();
                if (m1Img != null) { m1Img.color = new Color(0f, 0f, 0f, 0f); m1Img.raycastTarget = false; }

                DestroyIfExists(move1, "PersonaEdgeType");
                DestroyIfExists(move1, "PersonaOperatorSplash");
                HideParallaxDecor(move1.Find("Beam1"));
                HideParallaxDecor(move1.Find("Beam2"));
                HideParallaxDecor(move1.Find("Beam3"));

                // Delicate architectural blueprint crosshairs behind Stage
                StyleFineHairline(move1.Find("Strut1"), new Vector2(-395f, 20f), new Vector2(1.5f, 1280f), new Color(Ink.r, Ink.g, Ink.b, 0.10f));
                StyleFineHairline(move1.Find("Strut2"), new Vector2(-395f, 20f), new Vector2(1280f, 1.5f), new Color(Ink.r, Ink.g, Ink.b, 0.10f));

                UnityEngine.UI.Image opHalo = FindOrCreateDecorImage(move1, "PersonaOperatorHalo");
                RectTransform ohr = opHalo.rectTransform;
                ohr.anchorMin = ohr.anchorMax = new Vector2(0.5f, 0.5f);
                ohr.pivot = new Vector2(0.5f, 0.5f);
                ohr.anchoredPosition3D = new Vector3(-395f, 26f, 0f);
                ohr.sizeDelta = new Vector2(690f, 690f);
                ohr.localEulerAngles = Vector3.zero;
                ohr.localScale = Vector3.one;
                opHalo.sprite = sphereHome;
                opHalo.type = UnityEngine.UI.Image.Type.Simple;
                opHalo.preserveAspect = true;
                opHalo.color = new Color(1f, 1f, 1f, 0.94f);
                opHalo.raycastTarget = false;

                // Counter-rotating Vernier Ring + 128 BPM Sonar Pulse + 8 Floating Shards inside move1 (true 3D opposite parallax!)
                Vector2 stageCenter = new Vector2(-395f, 26f);
                UnityEngine.UI.Image hOrb = CreateCenteredFxImage(move1, "PromuseHomeOrbOuter", orbOuter, stageCenter, new Vector2(730f, 730f), new Color(1f, 1f, 1f, 0.72f));
                UnityEngine.UI.Image hPulse = CreateCenteredFxImage(move1, "PromuseHomePulse", pulseRing, stageCenter, new Vector2(660f, 660f), new Color(1f, 1f, 1f, 0f));

                homeRotators.Add(new PromuseMotionFX.RotatorEntry { target = ohr, degreesPerSecond = 4.5f });
                homeRotators.Add(new PromuseMotionFX.RotatorEntry { target = hOrb.rectTransform, degreesPerSecond = -10.0f });
                homePulses.Add(new PromuseMotionFX.PulseRingEntry { target = hPulse.rectTransform, graphic = hPulse, minScale = 0.74f, maxScale = 1.32f, maxAlpha = 0.28f, period = 1.875f, phase = 0.2f });

                Sprite[] hShards = { shardCyan, shardCrimson, shardRing };
                Vector2[] hStarts = {
                    new Vector2(-210f, -520f), new Vector2(-130f, -500f), new Vector2(-45f, -530f), new Vector2(30f, -490f),
                    new Vector2(-270f, -480f), new Vector2(-90f, -540f), new Vector2(65f, -510f), new Vector2(-165f, -520f)
                };
                for (int i = 0; i < hStarts.Length; i++)
                {
                    float sz = 14f + (i % 3) * 5f;
                    UnityEngine.UI.Image sh = CreateCenteredFxImage(move1, $"PromuseHomeShard{i}", hShards[i % hShards.Length], hStarts[i], new Vector2(sz, sz), new Color(1f, 1f, 1f, 0f));
                    homeDrifters.Add(new PromuseMotionFX.DrifterEntry
                    {
                        target = sh.rectTransform,
                        graphic = sh,
                        startPos = hStarts[i],
                        travel = new Vector2(220f, 1050f),
                        duration = 9.8f + i * 0.9f,
                        phase = i / (float)hStarts.Length,
                        spinSpeed = (i % 2 == 0 ? 1f : -1f) * (20f + i * 4f),
                        maxAlpha = 0.58f
                    });
                }

                Transform standby = move1.Find("StandbyOperator");
                if (standby != null)
                {
                    opHalo.transform.SetAsLastSibling();
                    hOrb.transform.SetAsLastSibling();
                    hPulse.transform.SetAsLastSibling();
                    standby.SetAsLastSibling();

                    RectTransform sr = (RectTransform)standby;
                    // How tall the splash stands and where its feet are belong to HomeStandbySetup. The
                    // theme only moves it sideways, onto the sphere.
                    sr.anchoredPosition3D = new Vector3(-370f, sr.anchoredPosition.y, -6f);
                }
            }

            // 3. Static Reference Layer (z = 0f): Arknights Mid-Left Circular LV Ring + Interlocking Obsidian NamePlate
            Vector2 ringPos = new Vector2(-832f, 76f);

            RectTransform playerPlate = FindRect(tr, "PlayerPlate");
            if (playerPlate != null)
            {
                playerPlate.anchoredPosition3D = new Vector3(-668f, 76f, 2f);
                playerPlate.sizeDelta = new Vector2(230f, 74f);
                playerPlate.localEulerAngles = Vector3.zero;
                playerPlate.localScale = Vector3.one;
                UnityEngine.UI.Image ppImg = playerPlate.GetComponent<UnityEngine.UI.Image>();
                if (ppImg != null)
                {
                    ppImg.sprite = namePlate;
                    ppImg.type = UnityEngine.UI.Image.Type.Simple;
                    ppImg.color = Color.white;
                    ppImg.raycastTarget = false;
                }
                UnityEngine.UI.Text banner = FindText(playerPlate, "Banner");
                if (banner != null) { banner.text = ""; banner.color = new Color(1f, 1f, 1f, 0f); }
            }

            RectTransform expTrack = FindRect(tr, "expTrack");
            if (expTrack != null)
            {
                expTrack.anchoredPosition3D = new Vector3(ringPos.x, ringPos.y, 0f);
                expTrack.sizeDelta = new Vector2(142f, 142f);
                expTrack.localScale = Vector3.one;
                UnityEngine.UI.Image img = expTrack.GetComponent<UnityEngine.UI.Image>();
                if (img != null)
                {
                    img.sprite = lvlTrack;
                    img.type = UnityEngine.UI.Image.Type.Simple;
                    img.color = Color.white;
                    img.raycastTarget = false;
                }
            }

            RectTransform expPct = FindRect(tr, "expPercentage");
            if (expPct != null)
            {
                expPct.anchoredPosition3D = new Vector3(ringPos.x, ringPos.y, -0.5f);
                expPct.sizeDelta = new Vector2(142f, 142f);
                expPct.localScale = Vector3.one;
                UnityEngine.UI.Image img = expPct.GetComponent<UnityEngine.UI.Image>();
                if (img != null)
                {
                    img.sprite = lvlFill;
                    img.type = UnityEngine.UI.Image.Type.Filled;
                    img.fillMethod = UnityEngine.UI.Image.FillMethod.Radial360;
                    img.fillOrigin = (int)UnityEngine.UI.Image.Origin360.Top;
                    img.fillClockwise = true;
                    img.color = Crimson;
                    img.raycastTarget = false;
                }
            }

            UnityEngine.UI.Text pLevel = FindText(tr, "playerLevel");
            if (pLevel != null)
            {
                pLevel.rectTransform.anchoredPosition3D = new Vector3(ringPos.x, ringPos.y + 10f, -1f);
                pLevel.rectTransform.sizeDelta = new Vector2(110f, 56f);
                pLevel.rectTransform.localScale = Vector3.one;
                StyleText(pLevel, condensedXB, 52, FontStyle.Normal, Ink, TextAnchor.MiddleCenter);
                RemoveEffects(pLevel.gameObject);
            }

            UnityEngine.UI.Text lvlCap = FindText(tr, "levelCaption");
            if (lvlCap != null)
            {
                lvlCap.text = "LV.";
                lvlCap.rectTransform.anchoredPosition3D = new Vector3(ringPos.x, ringPos.y - 26f, -1f);
                lvlCap.rectTransform.sizeDelta = new Vector2(80f, 24f);
                lvlCap.rectTransform.localScale = Vector3.one;
                StyleText(lvlCap, condensedB, 16, FontStyle.Normal, Cobalt, TextAnchor.MiddleCenter);
                RemoveEffects(lvlCap.gameObject);
            }

            UnityEngine.UI.Text pName = FindText(tr, "playerName");
            if (pName != null)
            {
                pName.rectTransform.anchoredPosition3D = new Vector3(-646f, 89f, 1f);
                pName.rectTransform.sizeDelta = new Vector2(166f, 36f);
                pName.rectTransform.localEulerAngles = Vector3.zero;
                pName.rectTransform.localScale = Vector3.one;
                StyleText(pName, condensedXB, 30, FontStyle.Normal, PureWhite, TextAnchor.MiddleLeft);
                RemoveEffects(pName.gameObject);
            }

            // Ensure crisp overlapping order: PlayerPlate behind -> expTrack -> expPercentage -> level text -> playerName
            if (playerPlate != null && expTrack != null)
            {
                int baseIdx = Math.Min(playerPlate.GetSiblingIndex(), expTrack.GetSiblingIndex());
                playerPlate.SetSiblingIndex(baseIdx);
                if (pName != null) pName.transform.SetSiblingIndex(baseIdx + 1);
                expTrack.SetSiblingIndex(baseIdx + 2);
                if (expPct != null) expPct.SetSiblingIndex(baseIdx + 3);
                if (pLevel != null) pLevel.transform.SetSiblingIndex(baseIdx + 4);
                if (lvlCap != null) lvlCap.transform.SetSiblingIndex(baseIdx + 5);
            }

            // 4. Static Top-Left Arknights Utility Icons (Stark White Framed Plates + Crisp Ink Glyphs + 3D Z-Lift!)
            StyleUtilityBox(tr.Find("SettingsIcon"), new Vector2(-872f, 466f), iconBox, iconSettings);
            StyleUtilityBox(tr.Find("AlertIcon"), new Vector2(-804f, 466f), iconBox, iconNotice);
            StyleUtilityBox(tr.Find("MailIcon"), new Vector2(-736f, 466f), iconBox, iconMail);
            StyleUtilityBox(tr.Find("CalendarIcon"), new Vector2(-668f, 466f), iconBox, iconCalendar);

            // 5. Near 3D Perspective Cockpit Layer (move2 -> RightPanel @ +15° Y & LeftPanel @ -20° Y!)
            RectTransform move2 = FindRect(tr, "move2");
            if (move2 != null)
            {
                move2.anchoredPosition3D = new Vector3(-20f, 37f, 0f);
                UnityEngine.UI.Image m2Img = move2.GetComponent<UnityEngine.UI.Image>();
                if (m2Img != null) { m2Img.color = new Color(0f, 0f, 0f, 0f); m2Img.raycastTarget = false; }

                // ---- RIGHT PANEL: TRUE 3D ARKNIGHTS PERSPECTIVE WING (+15° Y, z = -18f!) ----
                RectTransform rightPanel = FindRect(move2, "RightPanel");
                if (rightPanel != null)
                {
                    rightPanel.anchoredPosition3D = new Vector3(452f, -32f, -18f);
                    rightPanel.localEulerAngles = new Vector3(0f, 15f, 0f);
                    rightPanel.localScale = Vector3.one;

                    DestroyIfExists(rightPanel, "PersonaOperationSplash");

                    // Integrated Obsidian Clock Bar (Right-aligned flush to +420)
                    UnityEngine.UI.Text timeTxt = FindText(rightPanel, "time");
                    if (timeTxt != null)
                    {
                        UnityEngine.UI.Image timeBg = FindOrCreateDecorImage(rightPanel, "PersonaTimeRibbon");
                        timeBg.transform.SetSiblingIndex(0);
                        RectTransform tbr = timeBg.rectTransform;
                        tbr.anchorMin = tbr.anchorMax = new Vector2(0.5f, 0.5f);
                        tbr.pivot = new Vector2(0.5f, 0.5f);
                        tbr.anchoredPosition3D = new Vector3(260f, 470f, 0f);
                        tbr.sizeDelta = new Vector2(320f, 38f);
                        tbr.localEulerAngles = Vector3.zero;
                        tbr.localScale = Vector3.one;
                        timeBg.sprite = clockBar;
                        timeBg.type = UnityEngine.UI.Image.Type.Simple;
                        timeBg.color = Color.white;
                        timeBg.raycastTarget = false;

                        // Live pulsing cyan telemetry dot on LOCAL TIME bar
                        UnityEngine.UI.Image clkDot = CreateCenteredFxImage(timeBg.transform, "PromuseClockBeacon", null, new Vector2(-142f, 0f), new Vector2(9f, 9f), CyanAccent);
                        homeBreathers.Add(new PromuseMotionFX.BreatherEntry { graphic = clkDot, minAlpha = 0.25f, maxAlpha = 1.0f, speed = 3.5f, phase = 0f });

                        RectTransform trTime = timeTxt.rectTransform;
                        trTime.anchoredPosition3D = new Vector3(316f, 470f, -0.5f);
                        trTime.sizeDelta = new Vector2(188f, 32f);
                        trTime.localEulerAngles = Vector3.zero;
                        trTime.localScale = Vector3.one;
                        StyleText(timeTxt, condensedXB, 18, FontStyle.Normal, PureWhite, TextAnchor.MiddleRight);
                        RemoveEffects(timeTxt.gameObject);
                    }

                    // Ultra-Popping Stark-White & Obsidian Currency & Gem Ledger (Flush [-360..+420])
                    StyleWhiteCurrencySlot(rightPanel.Find("dragonCoinSlot"), new Vector2(-230f, 410f), 260f,
                        curPlateLead, iconLmd, null, "dragonCoin", "dragonCoinCaption", Cobalt, hasPlus: false);
                    StyleWhiteCurrencySlot(rightPanel.Find("syntheticJadeSlot"), new Vector2(34f, 410f), 264f,
                        curPlate, iconOrundum, iconPlusDark, "syntheticJade", "syntheticJadeCaption", CrimsonText, hasPlus: true);
                    StyleWhiteCurrencySlot(rightPanel.Find("sourceStoneSlot"), new Vector2(294f, 410f), 252f,
                        curPlate, iconOriginite, iconPlusGold, "sourceStone", "sourceStoneCaption", AmberText, hasPlus: true);

                    // =========================================================================
                    // 4-ROW ARKNIGHTS TACTICAL COMMAND DECK — MODERN ATLUS COUTURE (3D Z-Lift!)
                    // Every row spans [-420 .. +420] = 840px with crisp 16-18px gutters!
                    // =========================================================================

                    // ROW 1: HERO OPERATION TILE + INTEGRATED OBSIDIAN SANITY CHAMBER
                    RectTransform opTile = FindRect(rightPanel, "OperationTile");
                    if (opTile != null)
                    {
                        opTile.anchoredPosition3D = new Vector3(0f, 204f, 0f);
                        opTile.sizeDelta = new Vector2(840f, 250f);
                        opTile.localEulerAngles = Vector3.zero;
                        opTile.localScale = Vector3.one;

                        UnityEngine.UI.Image bg = opTile.GetComponent<UnityEngine.UI.Image>();
                        if (bg != null)
                        {
                            bg.sprite = tileOp;
                            bg.type = UnityEngine.UI.Image.Type.Simple;
                            bg.color = Color.white;
                            bg.raycastTarget = true;
                        }
                        UnityEngine.UI.Button btn = opTile.GetComponent<UnityEngine.UI.Button>();
                        if (btn != null) btn.transition = Selectable.Transition.None;

                        DestroyIfExists(opTile, "PersonaChevron");
                        UnityEngine.UI.Image slash = EnsureHoverSlash(opTile, hoverSlash);

                        UnityEngine.UI.Text cap = FindText(opTile, "Caption");
                        if (cap != null)
                        {
                            cap.text = "OPERATION";
                            cap.rectTransform.anchoredPosition = new Vector2(102f, -10f);
                            cap.rectTransform.sizeDelta = new Vector2(510f, 118f);
                            cap.rectTransform.localEulerAngles = Vector3.zero;
                            cap.rectTransform.localScale = Vector3.one;
                            StyleText(cap, displayFont, ScaledDisplay(70), FontStyle.Normal, PureWhite, TextAnchor.MiddleLeft);
                            RemoveEffects(cap.gameObject);
                            AddSharpShadow(cap.gameObject, Ink, new Vector2(4f, -4f));
                        }

                        UnityEngine.UI.Image accBot = FindImage(opTile, "AccentBottom");
                        if (accBot != null) { accBot.color = new Color(1f, 1f, 1f, 0f); accBot.raycastTarget = false; }

                        // Left Obsidian Sanity Module inside OperationTile (exact Arknights placement!)
                        RectTransform sanityBlock = FindRect(opTile, "SanityBlock");
                        if (sanityBlock != null)
                        {
                            sanityBlock.anchoredPosition = new Vector2(-296f, 4f);
                            sanityBlock.sizeDelta = new Vector2(246f, 232f);
                            sanityBlock.localEulerAngles = Vector3.zero;
                            sanityBlock.localScale = Vector3.one;

                            UnityEngine.UI.Image sbImg = sanityBlock.GetComponent<UnityEngine.UI.Image>();
                            if (sbImg != null) { sbImg.sprite = null; sbImg.color = new Color(0f, 0f, 0f, 0f); sbImg.raycastTarget = false; }

                            UnityEngine.UI.Text plus = FindText(sanityBlock, "plus");
                            if (plus != null)
                            {
                                plus.text = "+";
                                plus.rectTransform.anchoredPosition = new Vector2(94f, 89f);
                                plus.rectTransform.sizeDelta = new Vector2(30f, 30f);
                                plus.rectTransform.localScale = Vector3.one;
                                StyleText(plus, condensedXB, 24, FontStyle.Normal, PureWhite, TextAnchor.MiddleCenter);
                                RemoveEffects(plus.gameObject);
                            }

                            RectTransform strip = FindRect(sanityBlock, "SanityStrip");
                            if (strip != null)
                            {
                                strip.anchoredPosition = Vector2.zero;
                                strip.sizeDelta = new Vector2(246f, 232f);
                                strip.localScale = Vector3.one;
                                UnityEngine.UI.Image stImg = strip.GetComponent<UnityEngine.UI.Image>();
                                if (stImg != null) { stImg.sprite = null; stImg.color = new Color(0f, 0f, 0f, 0f); stImg.raycastTarget = false; }

                                UnityEngine.UI.Text sc = FindText(strip, "sanityCaption");
                                if (sc != null)
                                {
                                    sc.text = "01 // SANITY";
                                    sc.rectTransform.anchoredPosition = new Vector2(-36f, 82f);
                                    sc.rectTransform.sizeDelta = new Vector2(138f, 26f);
                                    sc.rectTransform.localScale = Vector3.one;
                                    StyleText(sc, condensedB, 17, FontStyle.Normal, CyanAccent, TextAnchor.MiddleLeft);
                                    RemoveEffects(sc.gameObject);
                                }

                                UnityEngine.UI.Text slashTxt = FindText(strip, "sanitySlash");
                                if (slashTxt != null)
                                {
                                    slashTxt.text = "/";
                                    slashTxt.rectTransform.anchoredPosition = new Vector2(18f, -14f);
                                    slashTxt.rectTransform.sizeDelta = new Vector2(20f, 44f);
                                    slashTxt.rectTransform.localScale = Vector3.one;
                                    StyleText(slashTxt, condensedB, 30, FontStyle.Normal, MutedWhite, TextAnchor.MiddleCenter);
                                    RemoveEffects(slashTxt.gameObject);
                                }

                                UnityEngine.UI.Text maxR = FindText(strip, "maxReason");
                                if (maxR != null)
                                {
                                    maxR.rectTransform.anchoredPosition = new Vector2(68f, -14f);
                                    maxR.rectTransform.sizeDelta = new Vector2(78f, 44f);
                                    maxR.rectTransform.localScale = Vector3.one;
                                    StyleText(maxR, condensedB, 32, FontStyle.Normal, MutedWhite, TextAnchor.MiddleLeft);
                                    RemoveEffects(maxR.gameObject);
                                }
                            }

                            UnityEngine.UI.Text reason = FindText(sanityBlock, "reason");
                            if (reason != null)
                            {
                                reason.rectTransform.anchoredPosition = new Vector2(-48f, -4f);
                                reason.rectTransform.sizeDelta = new Vector2(118f, 88f);
                                reason.rectTransform.localScale = Vector3.one;
                                StyleText(reason, condensedXB, 76, FontStyle.Normal, PureWhite, TextAnchor.MiddleRight);
                                RemoveEffects(reason.gameObject);
                            }
                        }

                        Configure3DTileFX(opTile.gameObject, slash, hoverLiftZ: -32f, hoverScale: 1.028f);
                        // Periodic diagonal specular sheen gliding across OperationTile's fiery crimson brush
                        AttachClippedSheen(opTile, sheenSprite, homeSheens, -160f, 440f, 0.85f, 4.2f, 0.10f, 0.65f, leftInset: 256f);
                    }

                    // ROW 2: SQUAD + OPERATORS
                    StyleArknightsAtlusTile(FindRect(rightPanel, "SquadTile"),
                        new Vector2(-250f, -20f), new Vector2(340f, 156f),
                        tileSquad, hoverSlash, "SQUAD", ScaledDisplay(46), Ink, hoverLiftZ: -26f);

                    RectTransform operatorsTile = FindRect(rightPanel, "OperatorsTile");
                    StyleArknightsAtlusTile(operatorsTile,
                        new Vector2(178f, -20f), new Vector2(484f, 156f),
                        tileOperators, hoverSlash, "OPERATORS", ScaledDisplay(46), Ink, hoverLiftZ: -26f);
                    if (operatorsTile != null)
                    {
                        UnityEngine.UI.Text sub = FindText(operatorsTile, "Subtitle");
                        if (sub != null) { sub.text = ""; sub.color = new Color(1f, 1f, 1f, 0f); }
                    }

                    // ROW 3: STORE (Cobalt) + RECRUIT (White) + HEADHUNTING (Obsidian/Vermilion)
                    StyleArknightsAtlusTile(FindRect(rightPanel, "StoreTile"),
                        new Vector2(-282f, -200f), new Vector2(276f, 160f),
                        tileStore, hoverSlash, "STORE", ScaledDisplay(42), PureWhite, hoverLiftZ: -26f);

                    StyleArknightsAtlusTile(FindRect(rightPanel, "RecruitTile"),
                        new Vector2(-22f, -200f), new Vector2(212f, 160f),
                        tileRecruit, hoverSlash, "RECRUIT", ScaledDisplay(34), Ink, hoverLiftZ: -26f);

                    StyleArknightsAtlusTile(FindRect(rightPanel, "HeadhuntTile"),
                        new Vector2(260f, -200f), new Vector2(320f, 160f),
                        tileHeadhunt, hoverSlash, "HEADHUNTING", ScaledDisplay(31), PureWhite, hoverLiftZ: -26f);

                    // ROW 4: MISSIONS (Vermilion Top Alert) + MANUFACTURE + DEPOT
                    RectTransform missionsTile = FindRect(rightPanel, "MissionsTile");
                    StyleArknightsAtlusTile(missionsTile,
                        new Vector2(-285.5f, -374f), new Vector2(269f, 144f),
                        tileMissions, hoverSlash, "MISSIONS", ScaledDisplay(35), Ink, hoverLiftZ: -26f);
                    if (missionsTile != null)
                    {
                        UnityEngine.UI.Image accTop = FindImage(missionsTile, "AccentTop");
                        if (accTop != null) { accTop.color = new Color(1f, 1f, 1f, 0f); accTop.raycastTarget = false; }
                    }

                    StyleArknightsAtlusTile(FindRect(rightPanel, "ManufactureTile"),
                        new Vector2(0f, -374f), new Vector2(270f, 144f),
                        tileManufacture, hoverSlash, "MANUFACTURE", ScaledDisplay(26), Ink, hoverLiftZ: -26f);

                    StyleArknightsAtlusTile(FindRect(rightPanel, "DepotTile"),
                        new Vector2(285.5f, -374f), new Vector2(269f, 144f),
                        tileDepot, hoverSlash, "DEPOT", ScaledDisplay(35), Ink, hoverLiftZ: -26f);

                    // 3D Cockpit Z-Swoop Entrance on RightPanel (zero conflict with move2 parallax or PersonaButtonFX!)
                    homeEntrances.Add(new PromuseMotionFX.EntranceEntry
                    {
                        target = rightPanel, offsetFrom = new Vector3(36f, 0f, 72f), scaleFrom = new Vector3(0.96f, 0.96f, 1f),
                        delay = 0.04f, duration = 0.44f, useBackEase = false, fadeTarget = null
                    });
                }

                // ---- LEFT PANEL: TRUE 3D ARKNIGHTS PERSPECTIVE LEFT WING (-20° Y, z = -24f!) ----
                RectTransform leftPanel = FindRect(move2, "LeftPanel");
                if (leftPanel != null)
                {
                    leftPanel.anchoredPosition3D = new Vector3(-764f, -408f, -24f);
                    leftPanel.localEulerAngles = new Vector3(0f, -20f, 0f);
                    leftPanel.localScale = Vector3.one;

                    RectTransform news = FindRect(leftPanel, "NewsPanel");
                    if (news != null)
                    {
                        news.anchoredPosition3D = new Vector3(-14f, 0f, 0f);
                        news.sizeDelta = new Vector2(282f, 162f);
                        news.localEulerAngles = Vector3.zero;
                        news.localScale = Vector3.one;

                        UnityEngine.UI.Image nImg = news.GetComponent<UnityEngine.UI.Image>();
                        if (nImg != null)
                        {
                            nImg.sprite = newsCard;
                            nImg.type = UnityEngine.UI.Image.Type.Simple;
                            nImg.color = Color.white;
                        }
                        UnityEngine.UI.Button nBtn = news.GetComponent<UnityEngine.UI.Button>();
                        if (nBtn != null) nBtn.transition = Selectable.Transition.None;

                        // A 16:9 screen cuts about 28 px off this card's left side, so its text starts further in.
                        RectTransform bLabel = FindRect(news, "BreakingLabel");
                        if (bLabel != null)
                        {
                            bLabel.anchoredPosition = new Vector2(-34f, 52f);
                            bLabel.sizeDelta = new Vector2(138f, 24f);
                            bLabel.localScale = Vector3.one;
                            UnityEngine.UI.Image blImg = bLabel.GetComponent<UnityEngine.UI.Image>();
                            if (blImg != null) { blImg.sprite = null; blImg.color = Crimson; blImg.raycastTarget = false; }
                            UnityEngine.UI.Text blTxt = FindText(bLabel, "BreakingText");
                            if (blTxt != null)
                            {
                                blTxt.text = "BREAKING NEWS";
                                blTxt.rectTransform.localScale = Vector3.one;
                                StyleText(blTxt, condensedXB, 14, FontStyle.Normal, PureWhite, TextAnchor.MiddleCenter);
                            }
                        }

                        Color[] barPalette = { Cobalt, CyanAccent, Crimson, Cobalt, PureWhite, CyanAccent, Cobalt };
                        for (int i = 0; i < 7; i++)
                        {
                            UnityEngine.UI.Image bar = FindImage(news, $"Bar{i}");
                            if (bar != null)
                            {
                                Color c = barPalette[i % barPalette.Length];
                                bar.color = new Color(c.r, c.g, c.b, 0.30f);
                                RectTransform br = bar.rectTransform;
                                br.pivot = new Vector2(0.5f, 0f);
                                br.anchoredPosition = new Vector2(-102f + i * 34f, -72f);
                                br.sizeDelta = new Vector2(22f, 62f);
                                homeEqBars.Add(br);
                            }
                        }

                        UnityEngine.UI.Text standBy = FindText(news, "StandBy");
                        if (standBy != null)
                        {
                            standBy.rectTransform.anchoredPosition = new Vector2(32f, -44f);
                            standBy.rectTransform.localScale = Vector3.one;
                            StyleText(standBy, condensedB, 14, FontStyle.Normal, MutedWhite, TextAnchor.MiddleLeft);
                        }

                        TextMeshProUGUI evTitle = FindTMP(news, "EventTitle");
                        if (evTitle != null)
                        {
                            evTitle.rectTransform.anchoredPosition = new Vector2(16f, 2f);
                            evTitle.rectTransform.sizeDelta = new Vector2(208f, 54f);
                            evTitle.rectTransform.localScale = Vector3.one;
                            evTitle.fontStyle = FontStyles.Bold;
                            evTitle.color = PureWhite;
                            evTitle.fontSize = 25f;
                            evTitle.alignment = TextAlignmentOptions.MidlineLeft;
                        }
                        TextMeshProUGUI evTime = FindTMP(news, "EventTime");
                        if (evTime != null)
                        {
                            evTime.rectTransform.anchoredPosition = new Vector2(16f, -42f);
                            evTime.rectTransform.sizeDelta = new Vector2(208f, 26f);
                            evTime.rectTransform.localScale = Vector3.one;
                            evTime.fontStyle = FontStyles.Bold;
                            evTime.color = CyanAccent;
                            evTime.fontSize = 15f;
                            evTime.alignment = TextAlignmentOptions.MidlineLeft;
                        }

                        UnityEngine.UI.Image nSlash = EnsureHoverSlash(news, hoverSlash);
                        Configure3DTileFX(news.gameObject, nSlash, hoverLiftZ: -22f, hoverScale: 1.035f);
                    }

                    // Side-by-Side Arknights PROFILE & ASSISTANT Vertical Dock Cards
                    StyleLeftDockButton(leftPanel.Find("ProfileButton"), new Vector2(204f, 0f), dockBtn, hoverSlash, iconProfile);
                    StyleLeftDockButton(leftPanel.Find("AssistantButton"), new Vector2(348f, 0f), dockBtn, hoverSlash, iconAssistant);

                    // 3D Cockpit Z-Swoop Entrance on LeftPanel
                    homeEntrances.Add(new PromuseMotionFX.EntranceEntry
                    {
                        target = leftPanel, offsetFrom = new Vector3(-36f, 0f, 72f), scaleFrom = new Vector3(0.96f, 0.96f, 1f),
                        delay = 0.08f, duration = 0.44f, useBackEase = false, fadeTarget = null
                    });
                }
            }

            // 6. Wire Living Zero-GC Motion Controller on HomeUI root (pointer parallax stays OFF so HomeUI.lua.txt owns move1/move2!)
            PromuseMotionFX homeMotion = root.GetComponent<PromuseMotionFX>();
            if (homeMotion == null) homeMotion = root.AddComponent<PromuseMotionFX>();
            homeMotion.rotators = homeRotators.ToArray();
            homeMotion.pulseRings = homePulses.ToArray();
            homeMotion.drifters = homeDrifters.ToArray();
            homeMotion.eqBars = homeEqBars.ToArray();
            homeMotion.eqMinScaleY = 0.18f;
            homeMotion.eqMaxScaleY = 1.0f;
            homeMotion.eqTempoBpm = 128f;
            homeMotion.sheenSweeps = homeSheens.ToArray();
            homeMotion.breathers = homeBreathers.ToArray();
            homeMotion.entrances = homeEntrances.ToArray();
            homeMotion.enablePointerParallax = false;

            PrefabUtility.SaveAsPrefabAsset(root, HomePrefabPath);
            Debug.Log("[PersonaUIThemeSetup] Saved Living True 3D Arknights x Modern Atlus HomeUI.prefab.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // -------------------------------------------------------------------------
    // Component Styling Helpers
    // -------------------------------------------------------------------------

    private static void StyleArknightsAtlusTile(
        RectTransform tile, Vector2 pos, Vector2 size,
        Sprite plateSprite, Sprite hoverSlashSprite,
        string captionText, int fontSize, Color textColor, float hoverLiftZ)
    {
        if (tile == null) return;
        tile.anchoredPosition3D = new Vector3(pos.x, pos.y, 0f);
        tile.sizeDelta = size;
        tile.localEulerAngles = Vector3.zero;
        tile.localScale = Vector3.one;

        UnityEngine.UI.Image bg = tile.GetComponent<UnityEngine.UI.Image>();
        if (bg != null)
        {
            bg.sprite = plateSprite;
            bg.type = UnityEngine.UI.Image.Type.Simple;
            bg.color = Color.white;
            bg.raycastTarget = true;
        }
        UnityEngine.UI.Button btn = tile.GetComponent<UnityEngine.UI.Button>();
        if (btn != null) btn.transition = Selectable.Transition.None;

        DestroyIfExists(tile, "PersonaChevron");
        UnityEngine.UI.Image slash = EnsureHoverSlash(tile, hoverSlashSprite);

        UnityEngine.UI.Text cap = FindText(tile, "Caption");
        if (cap != null)
        {
            cap.text = captionText;
            RectTransform cr = cap.rectTransform;
            cr.anchorMin = cr.anchorMax = new Vector2(0.5f, 0.5f);
            cr.pivot = new Vector2(0.5f, 0.5f);
            cr.anchoredPosition = new Vector2(4f, -size.y * 0.19f);
            cr.sizeDelta = new Vector2(size.x - 40f, size.y * 0.56f);
            cr.localEulerAngles = Vector3.zero;
            cr.localScale = Vector3.one;
            StyleText(cap, displayFont, fontSize, FontStyle.Normal, textColor, TextAnchor.MiddleLeft);
            RemoveEffects(cap.gameObject);
        }

        Configure3DTileFX(tile.gameObject, slash, hoverLiftZ, hoverScale: 1.035f);
    }

    private static void StyleWhiteCurrencySlot(
        Transform slot, Vector2 pos, float width,
        Sprite plateSprite, Sprite gemIconSprite, Sprite plusSprite,
        string valueName, string captionName, Color captionColor, bool hasPlus)
    {
        if (slot == null) return;
        RectTransform rt = (RectTransform)slot;
        rt.anchoredPosition3D = new Vector3(pos.x, pos.y, 0f);
        rt.sizeDelta = new Vector2(width, 74f);
        rt.localEulerAngles = Vector3.zero;
        rt.localScale = Vector3.one;

        UnityEngine.UI.Image plateBg = FindOrCreateDecorImage(slot, "PersonaRibbonBg");
        plateBg.transform.SetSiblingIndex(0);
        RectTransform rbr = plateBg.rectTransform;
        rbr.anchorMin = Vector2.zero;
        rbr.anchorMax = Vector2.one;
        rbr.offsetMin = Vector2.zero;
        rbr.offsetMax = Vector2.zero;
        plateBg.sprite = plateSprite;
        plateBg.type = UnityEngine.UI.Image.Type.Simple;
        plateBg.color = Color.white;
        plateBg.raycastTarget = false;

        UnityEngine.UI.Image icon = FindImage(slot, "Icon");
        if (icon != null)
        {
            icon.transform.SetAsLastSibling();
            icon.sprite = gemIconSprite;
            icon.type = UnityEngine.UI.Image.Type.Simple;
            icon.preserveAspect = true;
            icon.color = Color.white;
            icon.raycastTarget = false;
            icon.rectTransform.anchoredPosition = new Vector2(-width * 0.5f + 36f, 2f);
            icon.rectTransform.sizeDelta = new Vector2(44f, 44f);
            icon.rectTransform.localEulerAngles = Vector3.zero;
            icon.rectTransform.localScale = Vector3.one;
        }

        UnityEngine.UI.Text cap = FindText(slot, captionName);
        if (cap != null)
        {
            cap.rectTransform.anchoredPosition = new Vector2(-width * 0.5f + 112f, 16f);
            cap.rectTransform.sizeDelta = new Vector2(98f, 18f);
            cap.rectTransform.localScale = Vector3.one;
            StyleText(cap, condensedB, 14, FontStyle.Normal, captionColor, TextAnchor.MiddleLeft);
            RemoveEffects(cap.gameObject);
        }

        UnityEngine.UI.Text val = FindText(slot, valueName);
        if (val != null)
        {
            float rightPad = hasPlus ? 48f : 18f;
            float valW = width - 68f - rightPad;
            val.rectTransform.anchoredPosition = new Vector2(-width * 0.5f + 64f + valW * 0.5f, -8f);
            val.rectTransform.sizeDelta = new Vector2(valW, 38f);
            val.rectTransform.localScale = Vector3.one;
            StyleText(val, condensedXB, 34, FontStyle.Normal, Ink, TextAnchor.MiddleLeft);
            RemoveEffects(val.gameObject);
        }

        UnityEngine.UI.Image plus = FindImage(slot, "Plus");
        if (plus != null)
        {
            if (hasPlus && plusSprite != null)
            {
                plus.sprite = plusSprite;
                plus.type = UnityEngine.UI.Image.Type.Simple;
                plus.preserveAspect = true;
                plus.color = Color.white;
                plus.rectTransform.anchoredPosition = new Vector2(width * 0.5f - 28f, 2f);
                plus.rectTransform.sizeDelta = new Vector2(28f, 28f);
                plus.rectTransform.localScale = Vector3.one;
            }
            else
            {
                plus.color = new Color(1f, 1f, 1f, 0f);
            }
            plus.raycastTarget = false;
        }

        UnityEngine.UI.Text plusGlyph = FindText(slot, "PlusGlyph");
        if (plusGlyph != null) plusGlyph.color = new Color(1f, 1f, 1f, 0f);
    }

    private static void StyleUtilityBox(Transform icon, Vector2 pos, Sprite boxSprite, Sprite glyphSprite)
    {
        if (icon == null) return;
        RectTransform rt = (RectTransform)icon;
        rt.anchoredPosition3D = new Vector3(pos.x, pos.y, 0f);
        rt.sizeDelta = new Vector2(56f, 56f);
        rt.localEulerAngles = Vector3.zero;
        rt.localScale = Vector3.one;

        UnityEngine.UI.Image bg = icon.GetComponent<UnityEngine.UI.Image>();
        if (bg != null)
        {
            bg.sprite = boxSprite;
            bg.type = UnityEngine.UI.Image.Type.Simple;
            bg.color = Color.white;
            bg.raycastTarget = true;
        }

        UnityEngine.UI.Button btn = icon.GetComponent<UnityEngine.UI.Button>();
        if (btn != null) btn.transition = Selectable.Transition.None;

        DestroyIfExists(icon, "PersonaHoverSlash");

        foreach (Graphic g in icon.GetComponentsInChildren<Graphic>(true))
        {
            if (g.transform == icon || g.name == "Badge" || g.name == "PersonaGlyph") continue;
            g.color = new Color(1f, 1f, 1f, 0f);
            g.raycastTarget = false;
        }

        UnityEngine.UI.Image glyph = FindOrCreateDecorImage(icon, "PersonaGlyph");
        RectTransform gr = glyph.rectTransform;
        gr.anchorMin = gr.anchorMax = new Vector2(0.5f, 0.5f);
        gr.pivot = new Vector2(0.5f, 0.5f);
        gr.anchoredPosition = new Vector2(-2f, 2f);
        gr.sizeDelta = new Vector2(28f, 28f);
        gr.localEulerAngles = Vector3.zero;
        gr.localScale = Vector3.one;
        glyph.sprite = glyphSprite;
        glyph.type = UnityEngine.UI.Image.Type.Simple;
        glyph.preserveAspect = true;
        glyph.color = Color.white;
        glyph.raycastTarget = false;

        Transform badgeTf = icon.Find("Badge");
        if (badgeTf != null)
        {
            badgeTf.SetAsLastSibling();
            UnityEngine.UI.Image bImg = badgeTf.GetComponent<UnityEngine.UI.Image>();
            if (bImg != null)
            {
                bImg.color = Crimson;
                bImg.rectTransform.anchoredPosition = new Vector2(22f, 22f);
                bImg.rectTransform.sizeDelta = new Vector2(12f, 12f);
                bImg.raycastTarget = false;
            }
        }

        PersonaButtonFX fx = icon.gameObject.GetComponent<PersonaButtonFX>();
        if (fx == null) fx = icon.gameObject.AddComponent<PersonaButtonFX>();
        fx.hoverScale = 1.08f;
        fx.pressScale = 0.92f;
        fx.hoverOffset = new Vector2(0f, 3f);
        fx.hoverLiftZ = -12f;
        fx.hoverTiltZ = 0f;
        fx.duration = 0.10f;
        fx.highlightOverlay = null;
        fx.useTintShift = false;
        fx.chevronTarget = null;
        fx.iconPopTarget = gr;
        fx.iconHoverScale = 1.15f;
    }

    private static void StyleLeftDockButton(Transform btnTf, Vector2 pos, Sprite plateSprite, Sprite hoverSlashSprite, Sprite glyphSprite)
    {
        if (btnTf == null) return;
        RectTransform rt = (RectTransform)btnTf;
        rt.anchoredPosition3D = new Vector3(pos.x, pos.y, 0f);
        rt.sizeDelta = new Vector2(136f, 162f);
        rt.localEulerAngles = Vector3.zero;
        rt.localScale = Vector3.one;

        UnityEngine.UI.Image bg = btnTf.GetComponent<UnityEngine.UI.Image>();
        if (bg != null)
        {
            bg.sprite = plateSprite;
            bg.type = UnityEngine.UI.Image.Type.Simple;
            bg.color = Color.white;
        }
        UnityEngine.UI.Button btn = btnTf.GetComponent<UnityEngine.UI.Button>();
        if (btn != null) btn.transition = Selectable.Transition.None;

        foreach (Graphic g in btnTf.GetComponentsInChildren<Graphic>(true))
        {
            if (g.transform == btnTf || g.name == "Label" || g.name == "PersonaHoverSlash" || g.name == "PersonaGlyph") continue;
            g.color = new Color(1f, 1f, 1f, 0f);
            g.raycastTarget = false;
        }

        UnityEngine.UI.Image slash = EnsureHoverSlash(btnTf, hoverSlashSprite);

        UnityEngine.UI.Image glyph = FindOrCreateDecorImage(btnTf, "PersonaGlyph");
        RectTransform gr = glyph.rectTransform;
        gr.anchorMin = gr.anchorMax = new Vector2(0.5f, 0.5f);
        gr.pivot = new Vector2(0.5f, 0.5f);
        gr.anchoredPosition = new Vector2(-3f, 20f);
        gr.sizeDelta = new Vector2(44f, 44f);
        gr.localEulerAngles = Vector3.zero;
        gr.localScale = Vector3.one;
        glyph.sprite = glyphSprite;
        glyph.type = UnityEngine.UI.Image.Type.Simple;
        glyph.preserveAspect = true;
        glyph.color = Color.white;
        glyph.raycastTarget = false;

        TextMeshProUGUI lbl = FindTMP(btnTf, "Label");
        if (lbl != null)
        {
            lbl.rectTransform.anchoredPosition = new Vector2(-3f, -38f);
            lbl.rectTransform.sizeDelta = new Vector2(120f, 30f);
            lbl.rectTransform.localScale = Vector3.one;
            lbl.color = Ink;
            lbl.fontSize = 16f;
            lbl.fontStyle = FontStyles.Bold;
            lbl.alignment = TextAlignmentOptions.Center;
        }

        Configure3DTileFX(btnTf.gameObject, slash, hoverLiftZ: -22f, hoverScale: 1.04f, iconPop: gr);
    }

    private static void StyleArchitecturalButton(
        UnityEngine.UI.Button btn, Sprite plateSprite, Sprite hoverSlashSprite,
        string label, int fontSize, Color textColor, float hoverLiftZ)
    {
        if (btn == null) return;

        // The login buttons lock while a request is in flight. PersonaButtonFX draws hover and press;
        // the tint is kept for the locked state alone, or a slow sign-in looks like a dead button.
        btn.transition = Selectable.Transition.ColorTint;
        ColorBlock tint = ColorBlock.defaultColorBlock;
        tint.highlightedColor = tint.pressedColor = tint.selectedColor = Color.white;
        btn.colors = tint;
        HideRectangularEdges(btn.transform);

        UnityEngine.UI.Image bg = btn.GetComponent<UnityEngine.UI.Image>();
        if (bg != null)
        {
            bg.sprite = plateSprite;
            bg.type = UnityEngine.UI.Image.Type.Simple;
            bg.color = Color.white;
            bg.raycastTarget = true;
            btn.targetGraphic = bg;
        }

        DestroyIfExists(btn.transform, "PersonaChevron");
        UnityEngine.UI.Image slash = EnsureHoverSlash(btn.transform, hoverSlashSprite);

        UnityEngine.UI.Text txt = FindText(btn.transform, "Text") ?? btn.GetComponentInChildren<UnityEngine.UI.Text>(true);
        if (txt != null)
        {
            txt.text = label;
            RectTransform tr = txt.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(28f, 4f);
            tr.offsetMax = new Vector2(-18f, -2f);
            tr.localEulerAngles = Vector3.zero;
            tr.localScale = Vector3.one;
            StyleText(txt, condensedXB, fontSize, FontStyle.Normal, textColor, TextAnchor.MiddleCenter);
            RemoveEffects(txt.gameObject);
        }

        PersonaButtonFX fx = btn.gameObject.GetComponent<PersonaButtonFX>();
        if (fx == null) fx = btn.gameObject.AddComponent<PersonaButtonFX>();
        fx.hoverScale = 1.035f;
        fx.pressScale = 0.96f;
        fx.hoverOffset = new Vector2(-4f, 3f);
        fx.hoverLiftZ = hoverLiftZ;
        fx.hoverTiltZ = 0f;
        fx.duration = 0.11f;
        fx.highlightOverlay = slash;
        fx.highlightAlpha = 1f;
        fx.useTintShift = false;
        fx.chevronTarget = null;
        fx.iconPopTarget = null;
    }

    private static void StyleLoginFooterTab(Transform tf, Vector2 pos, Vector2 size, Sprite plateSprite, string label)
    {
        if (tf == null) return;
        RectTransform rt = (RectTransform)tf;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        rt.localEulerAngles = Vector3.zero;
        rt.localScale = Vector3.one;

        // The two footer tabs carry no Button - nothing opens from them - so they get the plate and the
        // caption, and no hover that would promise a press.
        HideRectangularEdges(tf);
        UnityEngine.UI.Image bg = tf.GetComponent<UnityEngine.UI.Image>();
        if (bg != null)
        {
            bg.sprite = plateSprite;
            bg.type = UnityEngine.UI.Image.Type.Simple;
            bg.color = Color.white;
            bg.raycastTarget = false;
        }

        UnityEngine.UI.Text txt = FindText(tf, "Text");
        if (txt != null)
        {
            txt.text = label;
            RectTransform tr = txt.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(18f, 2f);
            tr.offsetMax = new Vector2(-12f, -2f);
            tr.localScale = Vector3.one;
            StyleText(txt, condensedXB, 19, FontStyle.Normal, Ink, TextAnchor.MiddleCenter);
            RemoveEffects(txt.gameObject);
        }
    }

    private static void StyleBackChip(UnityEngine.UI.Button backBtn, Sprite plateSprite, Sprite hoverSlashSprite, float topBarHeight)
    {
        if (backBtn == null) return;
        RectTransform br = (RectTransform)backBtn.transform;
        br.anchorMin = br.anchorMax = new Vector2(0f, 1f);
        const float h = 52f;
        const float w = 168f;
        float desiredTop = -(topBarHeight + 16f);
        float y = desiredTop - (1f - br.pivot.y) * h;
        br.anchoredPosition = new Vector2(46f + br.pivot.x * w, y);
        br.sizeDelta = new Vector2(w, h);
        br.localEulerAngles = Vector3.zero;
        br.localScale = Vector3.one;
        StyleArchitecturalButton(backBtn, plateSprite, hoverSlashSprite, "\u2039 BACK", 22, Ink, hoverLiftZ: 0f);
    }

    private static void StylePromuseInput(InputField field, Sprite inputSprite, string placeholderText)
    {
        if (field == null) return;
        RectTransform rt = (RectTransform)field.transform;
        rt.sizeDelta = new Vector2(520f, 62f);
        rt.localEulerAngles = Vector3.zero;
        rt.localScale = Vector3.one;

        UnityEngine.UI.Image bg = field.GetComponent<UnityEngine.UI.Image>();
        if (bg != null)
        {
            bg.sprite = inputSprite;
            bg.type = UnityEngine.UI.Image.Type.Simple;
            bg.color = Color.white;
        }

        field.customCaretColor = true;
        field.caretColor = Crimson;
        field.selectionColor = new Color(Crimson.r, Crimson.g, Crimson.b, 0.45f);

        if (field.textComponent != null)
        {
            RectTransform tr = field.textComponent.rectTransform;
            tr.offsetMin = new Vector2(26f, 8f);
            tr.offsetMax = new Vector2(-18f, -6f);
            tr.localScale = Vector3.one;
            StyleText(field.textComponent, condensedB, 27, FontStyle.Normal, Ink, TextAnchor.MiddleLeft);
            RemoveEffects(field.textComponent.gameObject);
        }

        UnityEngine.UI.Text ph = field.placeholder as UnityEngine.UI.Text;
        if (ph != null)
        {
            ph.text = placeholderText;
            RectTransform pr = ph.rectTransform;
            pr.offsetMin = new Vector2(26f, 8f);
            pr.offsetMax = new Vector2(-18f, -6f);
            pr.localScale = Vector3.one;
            StyleText(ph, condensedB, 23, FontStyle.Normal, PlaceholderSlate, TextAnchor.MiddleLeft);
            RemoveEffects(ph.gameObject);
        }
    }

    private static UnityEngine.UI.Image EnsureHoverSlash(Transform parent, Sprite slashSprite)
    {
        UnityEngine.UI.Image slash = FindOrCreateDecorImage(parent, "PersonaHoverSlash");
        slash.transform.SetSiblingIndex(0);
        RectTransform sr = slash.rectTransform;
        sr.anchorMin = Vector2.zero;
        sr.anchorMax = Vector2.one;
        sr.offsetMin = new Vector2(2f, 6f);
        sr.offsetMax = new Vector2(-8f, -2f);
        sr.localEulerAngles = Vector3.zero;
        sr.localScale = new Vector3(0.08f, 1f, 1f);
        slash.sprite = slashSprite;
        slash.type = UnityEngine.UI.Image.Type.Simple;
        slash.color = new Color(1f, 1f, 1f, 0f);
        slash.raycastTarget = false;
        return slash;
    }

    private static void Configure3DTileFX(GameObject go, UnityEngine.UI.Image hoverSlash, float hoverLiftZ, float hoverScale, RectTransform iconPop = null)
    {
        PersonaButtonFX fx = go.GetComponent<PersonaButtonFX>();
        if (fx == null) fx = go.AddComponent<PersonaButtonFX>();
        fx.hoverScale = hoverScale;
        fx.pressScale = 0.965f;
        fx.hoverOffset = new Vector2(-5f, 4f);
        fx.hoverLiftZ = hoverLiftZ;
        fx.hoverTiltZ = 0f;
        fx.duration = 0.12f;
        fx.highlightOverlay = hoverSlash;
        fx.highlightAlpha = 1f;
        fx.useTintShift = false;
        fx.chevronTarget = null;
        fx.iconPopTarget = iconPop;
        fx.iconHoverScale = 1.16f;
    }

    // -------------------------------------------------------------------------
    // Generic Hierarchy & Text Helpers
    // -------------------------------------------------------------------------

    private static void HideParallaxDecor(Transform tf)
    {
        if (tf == null) return;
        UnityEngine.UI.Image img = tf.GetComponent<UnityEngine.UI.Image>();
        if (img != null) { img.color = new Color(1f, 1f, 1f, 0f); img.raycastTarget = false; }
    }

    private static void StyleFineHairline(Transform tf, Vector2 pos, Vector2 size, Color color)
    {
        if (tf == null) return;
        RectTransform rt = (RectTransform)tf;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        rt.localEulerAngles = Vector3.zero;
        rt.localScale = Vector3.one;
        UnityEngine.UI.Image img = tf.GetComponent<UnityEngine.UI.Image>();
        if (img != null) { img.sprite = null; img.color = color; img.raycastTarget = false; }
    }

    private static void HideRectangularEdges(Transform plate)
    {
        foreach (string edge in new[] { "EdgeTop", "EdgeBottom", "EdgeLeft", "EdgeRight" })
        {
            UnityEngine.UI.Image img = FindImage(plate, edge);
            if (img != null) { img.color = new Color(1f, 1f, 1f, 0f); img.raycastTarget = false; }
        }
    }

    private static void StyleNamedTextAt(Transform parent, string name, Font font, string text, int size, FontStyle style, Color color, Vector2 pos, Vector2 box)
    {
        UnityEngine.UI.Text t = FindText(parent, name);
        if (t == null) return;
        t.text = text;
        t.rectTransform.anchoredPosition = pos;
        t.rectTransform.sizeDelta = box;
        t.rectTransform.localScale = Vector3.one;
        StyleText(t, font, size, style, color, TextAnchor.MiddleCenter);
        RemoveEffects(t.gameObject);
    }

    private static void StyleText(UnityEngine.UI.Text txt, Font font, int size, FontStyle style, Color color, TextAnchor align, bool wrap = false)
    {
        if (txt == null) return;
        if (font != null) txt.font = font;
        txt.fontSize = size;
        txt.fontStyle = style;
        txt.color = color;
        txt.alignment = align;
        txt.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.resizeTextForBestFit = false;
    }

    private static void RemoveEffects(GameObject go)
    {
        foreach (Shadow s in go.GetComponents<Shadow>())
            UnityEngine.Object.DestroyImmediate(s);
    }

    private static void AddSharpShadow(GameObject go, Color color, Vector2 dist)
    {
        Shadow s = go.AddComponent<Shadow>();
        s.effectColor = color;
        s.effectDistance = dist;
        s.useGraphicAlpha = true;
    }

    private static void AddSharpOutline(GameObject go, Color color, Vector2 dist)
    {
        Outline o = go.AddComponent<Outline>();
        o.effectColor = color;
        o.effectDistance = dist;
        o.useGraphicAlpha = true;
    }

    private static UnityEngine.UI.Image CreateCenteredFxImage(Transform parent, string name, Sprite sprite, Vector2 pos, Vector2 size, Color color)
    {
        UnityEngine.UI.Image img = FindOrCreateDecorImage(parent, name);
        RectTransform rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = new Vector3(pos.x, pos.y, 0f);
        rt.sizeDelta = size;
        rt.localEulerAngles = Vector3.zero;
        rt.localScale = Vector3.one;
        img.sprite = sprite;
        img.type = UnityEngine.UI.Image.Type.Simple;
        img.preserveAspect = sprite != null;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static RectTransform[] BuildEqualizerStrip(Transform parent, string name, Vector2 pos, int count, float barWidth, float barHeight, float spacing)
    {
        DestroyIfExists(parent, name);
        GameObject host = new GameObject(name, typeof(RectTransform));
        host.layer = parent.gameObject.layer;
        RectTransform hr = (RectTransform)host.transform;
        hr.SetParent(parent, false);
        hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0.5f);
        hr.pivot = new Vector2(0.5f, 0.5f);
        hr.anchoredPosition = pos;
        float totalW = (count - 1) * spacing + barWidth;
        hr.sizeDelta = new Vector2(totalW, barHeight);
        hr.SetSiblingIndex(0);

        RectTransform[] bars = new RectTransform[count];
        for (int i = 0; i < count; i++)
        {
            GameObject b = new GameObject($"EqBar{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
            b.layer = host.layer;
            RectTransform br = (RectTransform)b.transform;
            br.SetParent(hr, false);
            br.anchorMin = br.anchorMax = new Vector2(0.5f, 0f);
            br.pivot = new Vector2(0.5f, 0f);
            float x = -totalW * 0.5f + barWidth * 0.5f + i * spacing;
            br.anchoredPosition = new Vector2(x, 0f);
            br.sizeDelta = new Vector2(barWidth, barHeight);

            UnityEngine.UI.Image img = b.GetComponent<UnityEngine.UI.Image>();
            // Dual-tone contrast: Cobalt/Crimson ink on cotton paper left, Luminous Cyan/White on cobalt right!
            bool rightHalf = i >= count / 2;
            img.color = rightHalf
                ? (i % 4 == 0 ? PureWhite : CyanAccent)
                : (i % 4 == 0 ? Crimson : Cobalt);
            img.raycastTarget = false;
            bars[i] = br;
        }
        return bars;
    }

    private static void AttachClippedSheen(
        RectTransform parent, Sprite sheenSprite, List<PromuseMotionFX.SheenEntry> list,
        float startX, float endX, float sweepDuration, float interval, float phase, float peakAlpha, float leftInset = 2f)
    {
        DestroyIfExists(parent, "PromuseSheenMask");
        GameObject maskGo = new GameObject("PromuseSheenMask", typeof(RectTransform), typeof(RectMask2D));
        maskGo.layer = parent.gameObject.layer;
        RectTransform mr = (RectTransform)maskGo.transform;
        mr.SetParent(parent, false);
        mr.anchorMin = Vector2.zero;
        mr.anchorMax = Vector2.one;
        mr.offsetMin = new Vector2(leftInset, 9f);
        mr.offsetMax = new Vector2(-9f, -2f);
        mr.SetAsLastSibling();

        UnityEngine.UI.Image sh = CreateCenteredFxImage(mr, "PromuseSheen", sheenSprite, new Vector2(startX, 0f), new Vector2(180f, parent.sizeDelta.y + 40f), new Color(1f, 1f, 1f, 0f));
        sh.preserveAspect = false;

        list.Add(new PromuseMotionFX.SheenEntry
        {
            target = sh.rectTransform,
            graphic = sh,
            startX = startX,
            endX = endX,
            sweepDuration = sweepDuration,
            interval = interval,
            phase = phase,
            peakAlpha = peakAlpha
        });
    }

    private static UnityEngine.UI.Image FindOrCreateDecorImage(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        if (existing != null)
        {
            UnityEngine.UI.Image ex = existing.GetComponent<UnityEngine.UI.Image>();
            if (ex != null) return ex;
        }
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        return go.GetComponent<UnityEngine.UI.Image>();
    }

    private static void DestroyIfExists(Transform parent, string name)
    {
        Transform tf = parent.Find(name);
        if (tf != null) UnityEngine.Object.DestroyImmediate(tf.gameObject);
    }

    private static RectTransform FindRect(Transform root, string path)
    {
        Transform t = root.Find(path);
        return t as RectTransform;
    }

    private static UnityEngine.UI.Image FindImage(Transform root, string path)
    {
        Transform t = root.Find(path);
        return t != null ? t.GetComponent<UnityEngine.UI.Image>() : null;
    }

    private static UnityEngine.UI.Text FindText(Transform root, string path)
    {
        Transform t = root.Find(path);
        return t != null ? t.GetComponent<UnityEngine.UI.Text>() : null;
    }

    private static TextMeshProUGUI FindTMP(Transform root, string path)
    {
        Transform t = root.Find(path);
        return t != null ? t.GetComponent<TextMeshProUGUI>() : null;
    }

    private static Color Hex(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out Color c);
        return c;
    }
}
