using TMPro;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;

using Formosa.MR.Rehabilitation;
using UnityEditor;
using UnityEngine;


/// <summary>
/// Solid mesh controls with SDF labels in the Formosa Sport Companion language (docs/formosa-design-language.md): warm cream surfaces,
/// orange buttons with a solid "lip" (hard drop, never blurred), small orange kicker titles, heavy rounded type.
/// Canvas units are millimetres at scale 0.001.
/// </summary>
public static class FormosaUiKit
{
    public static readonly Color Page = Hex("FEF8F4"), Card = Hex("FEEEDD"), Inner = Hex("FFE3CC"), Chip = Hex("F0E5DD");
    public static readonly Color Accent = Hex("FD8D33"), AccentDrop = Hex("D56B26"), AccentSoft = Hex("FEAA66");
    public static readonly Color Ink = Hex("474747"), Muted = Hex("80756E"), CardDrop = Hex("E8CFBC"), PillDrop = Hex("E0C6B0"), Action = Hex("954900");

    public const float PanelRadius = 16, KeyRadius = 10;
    static Font font;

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

    public static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var r = (RectTransform)go.transform; r.SetParent(parent, false); r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }

    public static RectTransform Badge(string name,Transform parent,Vector2 pos,Vector2 size)
    {
        var badge = Rect(name,parent,pos,size);
        badge.localPosition += Vector3.back*7;
        PanelGeometry.Plate(badge,size,10,8,Card,CardDrop);
        return badge;
    }

    public static void Plate(Transform holder, Vector2 size, float radius)
    {
        PanelGeometry.Plate(holder,size,radius,18,Page,CardDrop);
    }

    static TMP_FontAsset typeface;
    static TMP_FontAsset Typeface()
    {
        if (typeface) return typeface;
        const string path = "Assets/Fonts/Companion SDF.asset";
        typeface = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (typeface) return typeface;
        typeface = TMP_FontAsset.CreateFontAsset(Font,90,9,UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
            2048,2048,AtlasPopulationMode.Dynamic,true);
        typeface.name = "Companion SDF";
        AssetDatabase.CreateAsset(typeface,path);
        AssetDatabase.AddObjectToAsset(typeface.atlasTexture,typeface);
        AssetDatabase.AddObjectToAsset(typeface.material,typeface);
        AssetDatabase.SaveAssets();
        return typeface;
    }

    public static TMP_Text Label(Transform parent, string text, int size, Vector2 pos, Vector2 box, Color c, TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Bold)
    {
        var rect = Rect("Text",parent,pos,box);
        rect.localPosition += Vector3.back * .8f;
        var t = rect.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = Typeface();
        t.fontSize = size;
        t.fontStyle = style == FontStyle.Bold ? FontStyles.Bold : FontStyles.Normal;
        t.alignment = align == TextAnchor.MiddleLeft ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline;
        t.color = c; t.text = text; t.raycastTarget = false;
        t.richText = false;
        t.enableAutoSizing = true; t.fontSizeMax = size; t.fontSizeMin = size*.72f;
        return t;
    }

    /// <summary>Section title above a heading.</summary>
    public static void Heading(Transform parent, string kicker, string title, float y, float width)
    {
        Label(parent, kicker, 14, new Vector2(0, y + 16), new Vector2(width, 20), Action, TextAnchor.MiddleLeft);
        Label(parent, title, 27, new Vector2(0, y - 17), new Vector2(width, 34), Ink, TextAnchor.MiddleLeft).name = "PanelTitle";
    }

    static Material lettering;
    static Material KeyLettering()
    {
        if (lettering) return lettering;
        const string file = "Assets/Fonts/Companion Key SDF.mat";
        lettering = AssetDatabase.LoadAssetAtPath<Material>(file);
        if (!lettering)
        {
            lettering = new Material(Typeface().material);
            AssetDatabase.CreateAsset(lettering,file);
        }
        lettering.SetColor("_OutlineColor",Color.clear);
        lettering.SetFloat("_OutlineWidth",0f);
        lettering.SetFloat("_FaceDilate",.11f);
        lettering.DisableKeyword("OUTLINE_ON");
        EditorUtility.SetDirty(lettering);
        return lettering;
    }

    /// <summary>Moving enamel cap with a separate socket and a fixed SDK selection plane.</summary>
    public static StartMenu.Button Button(StartMenu menu, Transform parent, string action, string title, string sub, Vector2 pos, Vector2 size, bool primary, float radius = KeyRadius)
    {
        var socket = Rect("Socket_"+action,parent,pos,size);
        socket.localPosition += Vector3.back*5;
        PanelGeometry.Plate(socket,size+Vector2.one*4,radius+2,6,primary ? AccentDrop : PillDrop,CardDrop);
        var face = Rect("Cap_"+action,socket,Vector2.zero,size);
        face.localPosition = Vector3.back*15;
        var enamel = PanelGeometry.Plate(face,size,radius,16,primary ? Accent : Card,primary ? AccentDrop : PillDrop);
        var hit = Rect("Poke_"+action,socket,Vector2.zero,size);
        var plane = hit.gameObject.AddComponent<PlaneSurface>();
        plane.Facing = PlaneSurface.NormalFacing.Backward;
        var clip = hit.gameObject.AddComponent<BoundsClipper>();
        clip.Size = new Vector3(size.x-3,size.y-3,1);
        var patch = hit.gameObject.AddComponent<ClippedPlaneSurface>();
        patch.InjectAllClippedPlaneSurface(plane,new[]{clip});
        var poke = hit.gameObject.AddComponent<PokeInteractable>();
        poke.InjectAllPokeInteractable(patch);
        poke.EnterHoverNormal = .16f; poke.ExitHoverNormal = .18f;
        poke.MinThresholds.Enabled = true;
        poke.MinThresholds.MinNormal = .012f;
        bool hasSub = !string.IsNullOrEmpty(sub);
        var ink = primary ? Color.white : Action;
        var label = Label(face,title,size.y >= 80 ? (size.x<150 ? 22 : 25) : 19,new Vector2(0,hasSub ? (size.y >= 80 ? 14 : 10) : 0),new Vector2(size.x-30,32),ink);
        if (hasSub) Label(face,sub,13,new Vector2(0,size.y >= 80 ? -18 : -14),new Vector2(size.x-28,20),ink,TextAnchor.MiddleCenter,FontStyle.Normal);
        if (primary)
            foreach (var text in face.GetComponentsInChildren<TMP_Text>()) text.fontSharedMaterial = KeyLettering();
        var b = new StartMenu.Button { action = action, rect = face, enamel = enamel, label = label, poke = poke, primary = primary };
        menu.buttons.Add(b);
        return b;
    }
}
