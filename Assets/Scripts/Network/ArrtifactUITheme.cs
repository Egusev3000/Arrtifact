using UnityEngine;

public static class ArrtifactUITheme
{
    public static readonly Color BgTop = new(0.11f, 0.13f, 0.17f, 0.96f);
    public static readonly Color BgBottom = new(0.06f, 0.08f, 0.11f, 0.98f);
    public static readonly Color PanelBorder = new(0.24f, 0.28f, 0.36f, 0.85f);

    public static readonly Color SurfaceTop = new(0.16f, 0.19f, 0.25f, 0.95f);
    public static readonly Color SurfaceBottom = new(0.11f, 0.13f, 0.18f, 0.95f);
    public static readonly Color SurfaceBorder = new(0.26f, 0.31f, 0.40f, 0.90f);

    public static readonly Color HoverTop = new(0.22f, 0.26f, 0.34f, 0.98f);
    public static readonly Color HoverBottom = new(0.15f, 0.18f, 0.24f, 0.98f);

    public static readonly Color AccentTop = new(0.96f, 0.65f, 0.16f, 1.0f);
    public static readonly Color AccentBottom = new(0.78f, 0.44f, 0.08f, 1.0f);
    public static readonly Color AccentFlat = new(0.95f, 0.62f, 0.14f, 1.0f);

    public static readonly Color TextPrimary = new(0.94f, 0.95f, 0.97f, 1.0f);
    public static readonly Color TextSecondary = new(0.64f, 0.69f, 0.78f, 1.0f);
    public static readonly Color TextMuted = new(0.45f, 0.50f, 0.58f, 1.0f);
    public static readonly Color TextDanger = new(0.96f, 0.36f, 0.36f, 1.0f);

    public static Texture2D MakeGradientRoundedTex(int width, int height, int radius, Color topColor, Color bottomColor, Color borderColor, float borderThickness = 1.25f)
    {
        Texture2D tex = new(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        for (int y = 0; y < height; y++)
        {
            float t = height > 1 ? (float)y / (height - 1) : 0f;
            Color fill = Color.Lerp(bottomColor, topColor, t);

            if (y >= height - 3 && y < height - 1)
                fill = Color.Lerp(fill, Color.white, 0.06f);

            for (int x = 0; x < width; x++)
            {
                float dist = DistanceToRoundedBox(x + 0.5f, y + 0.5f, width, height, radius);
                if (dist > 0.5f)
                {
                    tex.SetPixel(x, y, Color.clear);
                }
                else if (dist > -borderThickness)
                {
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    tex.SetPixel(x, y, new Color(borderColor.r, borderColor.g, borderColor.b, borderColor.a * alpha));
                }
                else
                {
                    tex.SetPixel(x, y, fill);
                }
            }
        }

        tex.Apply();
        return tex;
    }

    public static Texture2D MakeVignetteBackdrop(int width, int height, Color centerColor, Color edgeColor)
    {
        Texture2D tex = new(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        Vector2 center = new(width * 0.5f, height * 0.55f);
        float maxDist = Vector2.Distance(Vector2.zero, center);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float d = Mathf.Clamp01(Vector2.Distance(new Vector2(x, y), center) / maxDist);
                float smooth = d * d * (3f - 2f * d);
                tex.SetPixel(x, y, Color.Lerp(centerColor, edgeColor, smooth));
            }
        }

        tex.Apply();
        return tex;
    }

    public static Texture2D MakeSolidTex(Color color)
    {
        Texture2D tex = new(1, 1, TextureFormat.RGBA32, false);
        tex.SetPixel(0, 0, color);
        tex.Apply();
        return tex;
    }

    private static float DistanceToRoundedBox(float px, float py, float w, float h, float r)
    {
        float cx = Mathf.Clamp(px, r, w - r);
        float cy = Mathf.Clamp(py, r, h - r);
        return Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy)) - r;
    }
}
