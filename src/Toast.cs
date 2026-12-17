using System;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MicPassthrough;

/// <summary>
/// A small on-screen message ("Volume 1.8") shown when a hotkey is used. Built from stock Unity
/// components only (no injected classes, which crash this game), in its own overlay canvas, with
/// the game's own UI font. Driven from the gameplay hook on the main thread.
/// </summary>
internal static class Toast
{
    private const float ShowSeconds = 1.6f, FadeSeconds = 0.4f;

    private static GameObject _root;
    private static CanvasGroup _group;
    private static TextMeshProUGUI _text;
    private static float _hideAt = -1f;
    private static bool _broken;

    public static void Show(string message, float now)
    {
        if (_broken) return;
        try
        {
            if (!EnsureBuilt()) return;
            _text.text = message;
            _group.alpha = 1f;
            _root.SetActive(true);
            _hideAt = now + ShowSeconds;
        }
        catch (Exception e) { Fail(e); }
    }

    public static void Update(float now)
    {
        if (_broken || _hideAt < 0f) return;
        try
        {
            if (_root == null) { _hideAt = -1f; return; }
            float left = _hideAt + FadeSeconds - now;
            if (left <= 0f) { Hide(); return; }
            _group.alpha = Mathf.Clamp01(left / FadeSeconds);
        }
        catch (Exception e) { Fail(e); }
    }

    public static void Hide()
    {
        _hideAt = -1f;
        try { if (_root != null) _root.SetActive(false); }
        catch (Exception e) { Fail(e); }
    }

    private static bool EnsureBuilt()
    {
        if (_root != null && _text != null) return true;

        TMP_FontAsset font = FindGameFont();
        if (font == null) { Plugin.Logger.LogWarning("On-screen messages disabled: no game font found"); _broken = true; return false; }

        _root = new GameObject("MicPassthroughToast");
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent(Il2CppType.Of<Canvas>()).Cast<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        var scaler = _root.AddComponent(Il2CppType.Of<CanvasScaler>()).Cast<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        _group = _root.AddComponent(Il2CppType.Of<CanvasGroup>()).Cast<CanvasGroup>();
        _group.interactable = false;
        _group.blocksRaycasts = false;

        // Dark pill near the top centre.
        var panel = new GameObject("Panel");
        panel.transform.SetParent(_root.transform, false);
        var bg = panel.AddComponent(Il2CppType.Of<Image>()).Cast<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.6f);
        bg.raycastTarget = false;
        var pr = panel.GetComponent<RectTransform>();
        pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 1f);
        pr.pivot = new Vector2(0.5f, 1f);
        pr.anchoredPosition = new Vector2(0f, -40f);
        pr.sizeDelta = new Vector2(560f, 64f);

        var label = new GameObject("Text");
        label.transform.SetParent(panel.transform, false);
        _text = label.AddComponent(Il2CppType.Of<TextMeshProUGUI>()).Cast<TextMeshProUGUI>();
        _text.font = font;
        _text.fontSize = 30f;
        _text.color = Color.white;
        _text.alignment = TextAlignmentOptions.Center;
        _text.raycastTarget = false;
        var tr = label.GetComponent<RectTransform>();
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = tr.offsetMax = Vector2.zero;

        _root.SetActive(false);
        return true;
    }

    /// <summary>The font of any text the game is showing, so the message matches its UI.</summary>
    private static TMP_FontAsset FindGameFont()
    {
        var shown = UnityEngine.Object.FindObjectOfType(Il2CppType.Of<TextMeshProUGUI>());
        if (shown != null)
        {
            var f = shown.Cast<TextMeshProUGUI>().font;
            if (f != null) return f;
        }
        var all = Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_FontAsset>());
        return all != null && all.Length > 0 ? all[0].Cast<TMP_FontAsset>() : TMP_Settings.defaultFontAsset;
    }

    private static void Fail(Exception e)
    {
        _broken = true;
        Plugin.Logger.LogWarning($"On-screen messages disabled: {e.Message}");
    }
}
