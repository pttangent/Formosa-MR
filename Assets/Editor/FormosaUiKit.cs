using System.IO;
using Formosa.MR.Rehabilitation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// World-space uGUI in the Formosa Sport Companion language (docs/formosa-design-language.md): warm cream surfaces,
/// orange pill buttons with a solid "lip" (hard drop, never blurred), small orange kicker titles, heavy rounded type.
/// Canvas units are millimetres at scale 0.001.
/// </summary>
public static class FormosaUiKit
{
    public static readonly Color Page = Hex("FEF8F4"), Card = Hex("FEEEDD"), Inner = Hex("FFE3CC"), Chip = Hex("F0E5DD");
    public static readonly Color Accent = Hex("FD8D33"), AccentDrop = Hex("D56B26"), AccentSoft = Hex("FEAA66");
    public static readonly Color Ink = Hex("474747"), Muted = Hex("80756E"), CardDrop = Hex("E8CFBC"), PillDrop = Hex("E0C6B0"), Action = Hex("954900");

    const string Dir = "Assets/UI";
    static Font font; static Sprite round;

    public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }

    public static Font Font
    {
        get
        {
            if (font) return font;
            font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/jf-openhuninn-2.1.ttf");
            if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font;
        }
    }

    /// <summary>9-sliced rounded rectangle (radius 32 px of a 128 px texture), generated once as an asset.</summary>
    public static Sprite Round
    {
        get
        {
            if (round) return round;
            var path = $"{Dir}/Rounded.png";
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Dir);
                const int n = 128, r = 32;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float cx = Mathf.Clamp(x + 0.5f, r, n - r), cy = Mathf.Clamp(y + 0.5f, r, n - r);
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                        tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(r - d + 0.5f)));
                    }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp.textureType != TextureImporterType.Sprite || imp.spriteBorder != new Vector4(32, 32, 32, 32))
            {
                imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
                imp.spriteBorder = new Vector4(32, 32, 32, 32); imp.mipmapEnabled = true; imp.alphaIsTransparency = true;
                imp.SaveAndReimport();
            }
            round = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            return round;
        }
    }

    public static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var r = (RectTransform)go.transform; r.SetParent(parent, false); r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }

    /// <summary>Rounded box; radius in mm (canvas units).</summary>
    public static Image Box(string name, Transform parent, Vector2 pos, Vector2 size, Color c, float radius = 24)
    {
        var img = Rect(name, parent, pos, size).gameObject.AddComponent<Image>();
        img.sprite = Round; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 32f / Mathf.Max(radius, 1f);
        img.color = c; img.raycastTarget = false;
        return img;
    }

    /// <summary>Card with the Companion hard lip below it.</summary>
    public static Image LipCard(string name, Transform parent, Vector2 pos, Vector2 size, Color? fill = null, float radius = 24, float lip = 6)
    {
        Box(name + "Lip", parent, pos + new Vector2(0, -lip), size, CardDrop, radius);
        return Box(name, parent, pos, size, fill ?? Card, radius);
    }

    public static Text Label(Transform parent, string text, int size, Vector2 pos, Vector2 box, Color c, TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold)
    {
        var t = Rect("Text", parent, pos, box).gameObject.AddComponent<Text>();
        t.font = Font; t.fontSize = size; t.fontStyle = style; t.alignment = align; t.color = c; t.text = text; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.lineSpacing = 1.1f;
        return t;
    }

    /// <summary>Orange kicker (small caps-style section title) above a heading.</summary>
    public static void Heading(Transform parent, string kicker, string title, float y, float width)
    {
        Label(parent, kicker, 12, new Vector2(0, y + 18), new Vector2(width, 18), Accent, TextAnchor.MiddleLeft);
        Label(parent, title, 24, new Vector2(0, y - 6), new Vector2(width, 32), Ink, TextAnchor.MiddleLeft);
    }

    /// <summary>Pill / tile button with lip; primary = orange on white text, secondary = cream with action-brown text.</summary>
    public static StartMenu.Button Button(StartMenu menu, Transform parent, string action, string title, string sub, Vector2 pos, Vector2 size, bool primary, float radius = 18)
    {
        var lip = Box("Lip_" + action, parent, pos + new Vector2(0, -5), size, primary ? AccentDrop : PillDrop, radius);
        var face = Box("Btn_" + action, parent, pos, size, primary ? Accent : Page, radius);
        bool hasSub = !string.IsNullOrEmpty(sub);
        var label = Label(face.transform, title, size.y >= 80 ? 24 : 18, new Vector2(0, hasSub ? 10 : 0), new Vector2(size.x - 12, 30), primary ? Color.white : Action);
        if (hasSub) Label(face.transform, sub, 12, new Vector2(0, -18), new Vector2(size.x - 12, 20), primary ? new Color(1, 1, 1, 0.85f) : Muted, TextAnchor.MiddleCenter, FontStyle.Normal);
        var b = new StartMenu.Button { action = action, rect = face.rectTransform, image = face, label = label, lip = lip.rectTransform, primary = primary };
        menu.buttons.Add(b);
        return b;
    }
}
