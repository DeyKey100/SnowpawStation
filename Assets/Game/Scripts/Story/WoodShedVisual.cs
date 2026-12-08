using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Процедурные lowpoly-меши, пиксель-арт атлас (128x128) и PSX-материал дровника.
/// Загружает запечённые ассеты из Resources/WoodShed, а если они ещё не сгенерированы —
/// строит детерминированно в памяти.
/// </summary>
public static class WoodShedAssets
{
    private const string ResourceFolder = "WoodShed/";
    private const string ErrorShaderName = "Hidden/InternalErrorShader";
    private const int AtlasSize = 128;

    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
    private static readonly int SnapRowsId = Shader.PropertyToID("_SnapRows");
    private static readonly int BumpMapId = Shader.PropertyToID("_BumpMap");
    private static readonly int MetallicGlossMapId = Shader.PropertyToID("_MetallicGlossMap");
    private static readonly int OcclusionMapId = Shader.PropertyToID("_OcclusionMap");
    private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");

    private static Mesh cachedFrameMesh;
    private static Mesh cachedLogRoundMesh;
    private static Mesh cachedLogSplitMesh;
    private static Material cachedMaterial;
    private static Texture2D cachedAtlas;

    // Регионы 128x128 атласа с внутренним отступом 2 px против перетекания UV.
    private static readonly Rect UvCorrugatedWall = PxRect(0, 64, 64, 128, 2f);
    private static readonly Rect UvFrostedRoof = PxRect(64, 64, 128, 128, 2f);
    private static readonly Rect UvIronFrame = PxRect(0, 32, 64, 64, 2f);
    private static readonly Rect UvFloorTray = PxRect(0, 0, 64, 32, 2f);
    private static readonly Rect UvLogEndGrain = PxRect(64, 32, 96, 64, 1.5f);
    private static readonly Rect UvLogHeartwood = PxRect(96, 32, 128, 64, 2f);
    private static readonly Rect UvLogBark = PxRect(64, 0, 128, 32, 2f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetCache()
    {
        cachedFrameMesh = null;
        cachedLogRoundMesh = null;
        cachedLogSplitMesh = null;
        cachedMaterial = null;
        cachedAtlas = null;
    }

    /// <summary>Возвращает запечённые или сгенерированные в памяти меши и материал дровника.</summary>
    public static void GetOrCreate(
        out Mesh frameMesh,
        out Mesh logRoundMesh,
        out Mesh logSplitMesh,
        out Material material)
    {
        if (IsValidRuntimeSet())
        {
            frameMesh = cachedFrameMesh;
            logRoundMesh = cachedLogRoundMesh;
            logSplitMesh = cachedLogSplitMesh;
            material = cachedMaterial;
            return;
        }

        Mesh resFrame = Resources.Load<Mesh>(ResourceFolder + "WoodShed_FrameMesh");
        Mesh resRound = Resources.Load<Mesh>(ResourceFolder + "WoodShed_LogRoundMesh");
        Mesh resSplit = Resources.Load<Mesh>(ResourceFolder + "WoodShed_LogSplitMesh");
        Material resMat = Resources.Load<Material>(ResourceFolder + "WoodShed_Material");

        if (resFrame != null && resRound != null && resSplit != null && IsMaterialUsable(resMat))
        {
            cachedFrameMesh = resFrame;
            cachedLogRoundMesh = resRound;
            cachedLogSplitMesh = resSplit;
            cachedMaterial = resMat;
        }
        else
        {
            cachedAtlas = CreateAtlasTexture();
            cachedFrameMesh = CreateFrameMesh();
            cachedLogRoundMesh = CreateLogRoundMesh();
            cachedLogSplitMesh = CreateLogSplitMesh();
            cachedMaterial = CreateMaterial(cachedAtlas);
        }

        frameMesh = cachedFrameMesh;
        logRoundMesh = cachedLogRoundMesh;
        logSplitMesh = cachedLogSplitMesh;
        material = cachedMaterial;
    }

    private static bool IsValidRuntimeSet()
    {
        return cachedFrameMesh != null &&
               cachedLogRoundMesh != null &&
               cachedLogSplitMesh != null &&
               IsMaterialUsable(cachedMaterial);
    }

    private static bool IsMaterialUsable(Material material)
    {
        if (material == null || material.shader == null || material.shader.name == ErrorShaderName)
        {
            return false;
        }

        if (material.HasProperty(BaseMapId))
        {
            return material.GetTexture(BaseMapId) != null;
        }

        return material.HasProperty(MainTexId) && material.GetTexture(MainTexId) != null;
    }

    public static Material CreateMaterial(Texture2D atlas)
    {
        Shader shader = Shader.Find("Snowpaw/PSX Lit Vertex Snap");
        if (shader == null)
        {
            Material reference = Resources.Load<Material>("ShopGoods/canister_Material");
            if (reference != null)
            {
                shader = reference.shader;
            }
        }
        if (shader == null)
        {
            shader = Shader.Find("Universal Render Pipeline/Lit");
        }

        Material mat = new Material(shader)
        {
            name = "WoodShed_Material"
        };

        if (mat.HasProperty(BaseMapId)) { mat.SetTexture(BaseMapId, atlas); }
        if (mat.HasProperty(MainTexId)) { mat.SetTexture(MainTexId, atlas); }
        if (mat.HasProperty(BaseColorId)) { mat.SetColor(BaseColorId, Color.white); }
        if (mat.HasProperty(ColorId)) { mat.SetColor(ColorId, Color.white); }
        if (mat.HasProperty(MetallicId)) { mat.SetFloat(MetallicId, 0f); }
        if (mat.HasProperty(SmoothnessId)) { mat.SetFloat(SmoothnessId, 0.15f); }
        if (mat.HasProperty(SnapRowsId)) { mat.SetFloat(SnapRowsId, 400f); }
        if (mat.HasProperty(BumpMapId)) { mat.SetTexture(BumpMapId, Texture2D.normalTexture); }
        if (mat.HasProperty(MetallicGlossMapId)) { mat.SetTexture(MetallicGlossMapId, Texture2D.whiteTexture); }
        if (mat.HasProperty(OcclusionMapId)) { mat.SetTexture(OcclusionMapId, Texture2D.whiteTexture); }
        if (mat.HasProperty(EmissionMapId)) { mat.SetTexture(EmissionMapId, Texture2D.blackTexture); }

        return mat;
    }

    public static Texture2D CreateAtlasTexture()
    {
        Texture2D tex = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, mipChain: false)
        {
            name = "WoodShed_Atlas",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        Color32[] pixels = new Color32[AtlasSize * AtlasSize];
        System.Random rng = new System.Random(198703);

        // 1. Верх-лево (x: 0..63, y: 64..127) — Гофрированный крашеный лист (профнастил).
        Color32 wallBase = Hex(0x6E838F);
        Color32 wallWaveHi = Hex(0x8EA4B0);
        Color32 wallWaveLo = Hex(0x4B5C66);
        Color32 rivetDark = Hex(0x333F47);
        Color32 rivetLight = Hex(0xAEBFD0);
        Color32 rust = Hex(0x7A523B);
        Color32 frost = Hex(0xA8B7C0);

        for (int y = 64; y < 128; y++)
        {
            int localY = y - 64;
            for (int x = 0; x < 64; x++)
            {
                int wave = x % 8;
                Color32 c = wave <= 2 ? wallWaveHi : (wave >= 5 && wave <= 6 ? wallWaveLo : wallBase);
                c = Jitter(c, rng, 5);

                // Горизонтальные швы и заклёпки сверху и снизу листа.
                if (localY == 5 || localY == 58)
                {
                    c = Jitter(wallWaveLo, rng, 3);
                }
                if ((localY == 4 || localY == 59) && (x % 8 == 1))
                {
                    c = rivetDark;
                }
                if ((localY == 5 || localY == 60) && (x % 8 == 1))
                {
                    c = rivetLight;
                }

                // Лёгкая ржавчина и изморозь у нижней кромки.
                if (localY < 10 && rng.NextDouble() < (10 - localY) * 0.035)
                {
                    c = rng.NextDouble() < 0.6 ? rust : frost;
                }

                SetPixel(pixels, x, y, c);
            }
        }

        // 2. Верх-право (x: 64..127, y: 64..127) — Оцинкованная крыша с инеем и наледью.
        Color32 roofBase = Hex(0x768894);
        Color32 roofHi = Hex(0x95A8B4);
        Color32 roofLo = Hex(0x54646E);
        Color32 snowLight = Hex(0xE0E6EC);
        Color32 snowMid = Hex(0xCAD2DA);

        for (int y = 64; y < 128; y++)
        {
            int localY = y - 64;
            for (int x = 64; x < 128; x++)
            {
                int localX = x - 64;
                int wave = localX % 8;
                Color32 c = wave <= 1 ? roofHi : (wave >= 5 && wave <= 6 ? roofLo : roofBase);
                c = Jitter(c, rng, 5);

                float edgeBias = (localY < 14 || localY > 52) ? 0.42f : 0.14f;
                float ribValley = (wave >= 4 && wave <= 6) ? 0.18f : 0f;
                float patchNoise = Mathf.Sin(localX * 0.31f + localY * 0.23f) * 0.5f + 0.5f;
                if (patchNoise * 0.55f + rng.NextDouble() * 0.45f > 1f - (edgeBias + ribValley))
                {
                    c = Jitter(rng.NextDouble() < 0.55 ? snowLight : snowMid, rng, 3);
                }

                SetPixel(pixels, x, y, c);
            }
        }

        // 3a. Низ-лево верх (x: 0..63, y: 32..63) — Каркас из металлического уголка.
        Color32 frameBase = Hex(0x455159);
        Color32 frameHi = Hex(0x5E6D77);
        Color32 frameLo = Hex(0x303940);
        Color32 frameRust = Hex(0x7D4D34);

        for (int y = 32; y < 64; y++)
        {
            int localY = y - 32;
            for (int x = 0; x < 64; x++)
            {
                Color32 c = frameBase;
                if (localY <= 2 || x <= 2) { c = frameHi; }
                else if (localY >= 29 || x >= 61) { c = frameLo; }
                c = Jitter(c, rng, 4);

                if (rng.NextDouble() < 0.04)
                {
                    c = frameRust;
                }
                if ((x == 6 || x == 57) && (localY == 6 || localY == 25))
                {
                    c = rivetLight;
                }

                SetPixel(pixels, x, y, c);
            }
        }

        // 3b. Низ-лево низ (x: 0..63, y: 0..31) — Стальной поддон с древесной щепой и снегом.
        Color32 trayBase = Hex(0x4B565D);
        Color32 trayTread = Hex(0x5B676F);
        Color32 woodChip = Hex(0xBC905B);
        Color32 snowDust = Hex(0xBAC4CC);

        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                bool tread = ((x + y) % 6 == 0) && ((x - y + 64) % 6 <= 1);
                Color32 c = Jitter(tread ? trayTread : trayBase, rng, 4);

                double roll = rng.NextDouble();
                if (roll < 0.035)
                {
                    c = woodChip;
                }
                else if (roll < 0.075)
                {
                    c = snowDust;
                }

                SetPixel(pixels, x, y, c);
            }
        }

        // 4a. Низ-право верх-лево (x: 64..95, y: 32..63) — Спилы поленьев с годичными кольцами.
        Color32 woodCore = Hex(0xE5C28A);
        Color32 woodMid = Hex(0xD6AE73);
        Color32 woodRing = Hex(0xB5864E);
        Color32 woodCrack = Hex(0x754F2E);
        Color32 barkEdge = Hex(0x4A3322);
        Color32 barkOuter = Hex(0x372519);

        for (int y = 32; y < 64; y++)
        {
            for (int x = 64; x < 96; x++)
            {
                float dx = (x + 0.5f) - 80f;
                float dy = (y + 0.5f) - 48f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);

                Color32 c;
                if (r >= 14.5f)
                {
                    c = Jitter(barkOuter, rng, 3);
                }
                else if (r >= 12.4f)
                {
                    c = Jitter(barkEdge, rng, 4);
                }
                else
                {
                    float ringPhase = Mathf.Repeat(r / 3.2f, 1f);
                    if (r < 1.8f)
                    {
                        c = woodCrack;
                    }
                    else if (ringPhase > 0.72f)
                    {
                        c = woodRing;
                    }
                    else
                    {
                        c = (r < 7.5f) ? woodCore : woodMid;
                    }

                    // Тонкая радиальная трещина высыхания.
                    if (dx > 0f && Mathf.Abs(dy - dx * 0.25f) < 0.65f && r < 11.5f)
                    {
                        c = woodCrack;
                    }

                    c = Jitter(c, rng, 4);
                }

                SetPixel(pixels, x, y, c);
            }
        }

        // 4b. Низ-право верх-право (x: 96..127, y: 32..63) — Расколотая золотистая сердцевина.
        Color32 splitBright = Hex(0xE0BB83);
        Color32 splitMid = Hex(0xCDA368);
        Color32 splitDark = Hex(0xB5874E);
        Color32 splitKnot = Hex(0x8A5F36);

        for (int y = 32; y < 64; y++)
        {
            int localY = y - 32;
            for (int x = 96; x < 128; x++)
            {
                int localX = x - 96;
                float wave = Mathf.Sin(localX * 0.45f + Mathf.Sin(localY * 0.22f) * 1.4f);
                Color32 c = wave > 0.45f ? splitBright : (wave < -0.45f ? splitDark : splitMid);

                float kdx = localX - 20f;
                float kdy = localY - 14f;
                if (kdx * kdx * 0.6f + kdy * kdy < 6.5f)
                {
                    c = splitKnot;
                }

                c = Jitter(c, rng, 4);
                SetPixel(pixels, x, y, c);
            }
        }

        // 4c. Низ-право низ (x: 64..127, y: 0..31) — Грубая кора.
        Color32 barkMid = Hex(0x5B402C);
        Color32 barkDeep = Hex(0x463020);
        Color32 barkRidge = Hex(0x70523B);
        Color32 barkFrost = Hex(0x9BA3A8);

        for (int y = 0; y < 32; y++)
        {
            for (int x = 64; x < 128; x++)
            {
                int localX = x - 64;
                float furrow = Mathf.Sin(localX * 0.6f + Mathf.Sin(y * 0.35f) * 1.5f);
                Color32 c = furrow > 0.4f ? barkRidge : (furrow < -0.45f ? barkDeep : barkMid);
                c = Jitter(c, rng, 5);
                if (rng.NextDouble() < 0.025)
                {
                    c = barkFrost;
                }

                SetPixel(pixels, x, y, c);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        return tex;
    }

    public static Mesh CreateFrameMesh()
    {
        List<Vector3> verts = new List<Vector3>(512);
        List<Vector2> uvs = new List<Vector2>(512);
        List<int> tris = new List<int>(768);

        // 1. Четыре угловые стойки-опоры из уголка (низ на y = -0.12, уходит на 2 см в снег при y = -0.10).
        const float postW = 0.055f;
        const float postX = 0.635f;
        const float postZFront = -0.285f;
        const float postZBack = 0.225f;
        const float footY = -0.12f;

        AddBox(verts, uvs, tris, new Vector3(-postX, (footY + 0.84f) * 0.5f, postZFront), new Vector3(postW, 0.84f - footY, postW), UvIronFrame);
        AddBox(verts, uvs, tris, new Vector3(postX, (footY + 0.84f) * 0.5f, postZFront), new Vector3(postW, 0.84f - footY, postW), UvIronFrame);
        AddBox(verts, uvs, tris, new Vector3(-postX, (footY + 0.77f) * 0.5f, postZBack), new Vector3(postW, 0.77f - footY, postW), UvIronFrame);
        AddBox(verts, uvs, tris, new Vector3(postX, (footY + 0.77f) * 0.5f, postZBack), new Vector3(postW, 0.77f - footY, postW), UvIronFrame);

        // 2. Приподнятый металлический поддон (дно) и низкие бортики спереди/сзади для укладки поленьев.
        AddBox(verts, uvs, tris, new Vector3(0f, -0.01f, -0.03f), new Vector3(1.27f, 0.04f, 0.53f), UvFloorTray);
        AddBox(verts, uvs, tris, new Vector3(0f, 0.025f, -0.28f), new Vector3(1.215f, 0.03f, 0.03f), UvIronFrame);
        AddBox(verts, uvs, tris, new Vector3(0f, 0.025f, 0.22f), new Vector3(1.215f, 0.03f, 0.03f), UvIronFrame);

        // 3. Две глухие параллельные боковые стенки (-X и +X) из профнастила (передняя -Z и задняя +Z полностью пустые).
        AddTaperedSideWall(verts, uvs, tris, -0.645f, -0.610f, -0.26f, 0.20f, 0.01f, 0.835f, 0.768f, UvCorrugatedWall);
        AddTaperedSideWall(verts, uvs, tris, 0.610f, 0.645f, -0.26f, 0.20f, 0.01f, 0.835f, 0.768f, UvCorrugatedWall);

        // Наружные ребра жёсткости и горизонтальный пояс на боковых стенках для чёткой читаемости силуэта.
        for (int side = -1; side <= 1; side += 2)
        {
            float ribX = side * 0.653f;
            AddBox(verts, uvs, tris, new Vector3(ribX, 0.405f, -0.11f), new Vector3(0.016f, 0.77f, 0.032f), UvIronFrame);
            AddBox(verts, uvs, tris, new Vector3(ribX, 0.395f, 0.06f), new Vector3(0.016f, 0.75f, 0.032f), UvIronFrame);
            AddBox(verts, uvs, tris, new Vector3(ribX, 0.41f, -0.03f), new Vector3(0.014f, 0.035f, 0.46f), UvIronFrame);
        }

        // 4. Верхние стяжки открытого переднего и заднего проёмов (вся остальная плоскость -Z и +Z открыта).
        AddBox(verts, uvs, tris, new Vector3(0f, 0.8175f, postZFront), new Vector3(1.215f, 0.045f, 0.045f), UvIronFrame);
        AddBox(verts, uvs, tris, new Vector3(0f, 0.7475f, postZBack), new Vector3(1.215f, 0.045f, 0.045f), UvIronFrame);

        // 5. Односкатная металлическая крыша с рёбрами фальца.
        AddSlopedRoofPlate(
            verts, uvs, tris,
            -0.705f, 0.705f,
            -0.355f, 0.275f,
            0.840f, 0.765f,
            0.035f,
            UvFrostedRoof,
            UvIronFrame);

        float[] seamXs = { -0.56f, -0.28f, 0f, 0.28f, 0.56f };
        for (int i = 0; i < seamXs.Length; i++)
        {
            AddSlopedRoofPlate(
                verts, uvs, tris,
                seamXs[i] - 0.014f, seamXs[i] + 0.014f,
                -0.355f, 0.275f,
                0.875f, 0.800f,
                0.022f,
                UvFrostedRoof,
                UvIronFrame);
        }

        return FinalizeMesh("WoodShed_FrameMesh", verts, uvs, tris);
    }

    public static Mesh CreateLogRoundMesh()
    {
        List<Vector3> verts = new List<Vector3>(160);
        List<Vector2> uvs = new List<Vector2>(160);
        List<int> tris = new List<int>(240);

        const int sides = 7;
        const float radius = 0.150f;
        const float midRadius = 0.156f;
        const float halfLen = 0.24f;

        Vector3[] frontRing = new Vector3[sides];
        Vector3[] midRing = new Vector3[sides];
        Vector3[] backRing = new Vector3[sides];

        for (int i = 0; i < sides; i++)
        {
            float angle = (i / (float)sides) * Mathf.PI * 2f;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            frontRing[i] = new Vector3(cos * radius, sin * radius, -halfLen);
            midRing[i] = new Vector3(cos * midRadius, sin * midRadius, 0f);
            backRing[i] = new Vector3(cos * radius, sin * radius, halfLen);
        }

        for (int i = 0; i < sides; i++)
        {
            int next = (i + 1) % sides;
            Vector3 midNormal = ((frontRing[i] + frontRing[next]) * 0.5f);
            midNormal.z = 0f;
            midNormal.Normalize();

            float u0 = Mathf.Lerp(UvLogBark.xMin, UvLogBark.xMax, i / (float)sides);
            float u1 = Mathf.Lerp(UvLogBark.xMin, UvLogBark.xMax, (i + 1) / (float)sides);
            float vMid = (UvLogBark.yMin + UvLogBark.yMax) * 0.5f;

            AddQuadRawUv(
                verts, uvs, tris,
                frontRing[i], frontRing[next], midRing[next], midRing[i],
                midNormal,
                new Vector2(u0, UvLogBark.yMin),
                new Vector2(u1, UvLogBark.yMin),
                new Vector2(u1, vMid),
                new Vector2(u0, vMid));

            AddQuadRawUv(
                verts, uvs, tris,
                midRing[i], midRing[next], backRing[next], backRing[i],
                midNormal,
                new Vector2(u0, vMid),
                new Vector2(u1, vMid),
                new Vector2(u1, UvLogBark.yMax),
                new Vector2(u0, UvLogBark.yMax));
        }

        // Плоские спилы (-Z и +Z) с годичными кольцами.
        AddPolygonEndCap(verts, uvs, tris, frontRing, new Vector3(0f, 0f, -halfLen), Vector3.back, radius, UvLogEndGrain);
        AddPolygonEndCap(verts, uvs, tris, backRing, new Vector3(0f, 0f, halfLen), Vector3.forward, radius, UvLogEndGrain);

        return FinalizeMesh("WoodShed_LogRoundMesh", verts, uvs, tris);
    }

    public static Mesh CreateLogSplitMesh()
    {
        List<Vector3> verts = new List<Vector3>(160);
        List<Vector2> uvs = new List<Vector2>(160);
        List<int> tris = new List<int>(240);

        // Колун отколол сектор снизу-справа: 5 граней коры по дуге 235° + 2 плоские грани раскола к центру.
        const int barkSegs = 5;
        const float radius = 0.156f;
        const float halfLen = 0.24f;
        const float startDeg = -25f;
        const float endDeg = 210f;

        int ringCount = barkSegs + 2; // +5 дуга коры (6 точек) + 1 внутренняя точка раскола
        Vector3[] frontProfile = new Vector3[ringCount];
        Vector3[] backProfile = new Vector3[ringCount];

        for (int i = 0; i <= barkSegs; i++)
        {
            float rad = Mathf.Lerp(startDeg, endDeg, i / (float)barkSegs) * Mathf.Deg2Rad;
            float x = Mathf.Cos(rad) * radius;
            float y = Mathf.Sin(rad) * radius;
            frontProfile[i] = new Vector3(x, y, -halfLen);
            backProfile[i] = new Vector3(x, y, halfLen);
        }

        // Внутренняя вершина клина раскола (чуть смещена от оси для естественного объёма).
        Vector3 splitRidgeOffset = new Vector3(-0.015f, -0.025f, 0f);
        frontProfile[barkSegs + 1] = new Vector3(splitRidgeOffset.x, splitRidgeOffset.y, -halfLen);
        backProfile[barkSegs + 1] = new Vector3(splitRidgeOffset.x, splitRidgeOffset.y, halfLen);

        // Грани коры.
        for (int i = 0; i < barkSegs; i++)
        {
            Vector3 p0 = frontProfile[i];
            Vector3 p1 = frontProfile[i + 1];
            Vector3 normal = new Vector3(p0.x + p1.x, p0.y + p1.y, 0f).normalized;
            float u0 = Mathf.Lerp(UvLogBark.xMin, UvLogBark.xMax, i / (float)barkSegs);
            float u1 = Mathf.Lerp(UvLogBark.xMin, UvLogBark.xMax, (i + 1) / (float)barkSegs);

            AddQuadRawUv(
                verts, uvs, tris,
                frontProfile[i], frontProfile[i + 1], backProfile[i + 1], backProfile[i],
                normal,
                new Vector2(u0, UvLogBark.yMin),
                new Vector2(u1, UvLogBark.yMin),
                new Vector2(u1, UvLogBark.yMax),
                new Vector2(u0, UvLogBark.yMax));
        }

        // Две плоские грани светлой сердцевины раскола.
        AddSplitFace(verts, uvs, tris, frontProfile[barkSegs], frontProfile[barkSegs + 1], backProfile[barkSegs + 1], backProfile[barkSegs], UvLogHeartwood);
        AddSplitFace(verts, uvs, tris, frontProfile[barkSegs + 1], frontProfile[0], backProfile[0], backProfile[barkSegs + 1], UvLogHeartwood);

        // Торцы с годичными кольцами.
        Vector3 frontCentroid = new Vector3(-0.01f, 0.02f, -halfLen);
        Vector3 backCentroid = new Vector3(-0.01f, 0.02f, halfLen);
        AddPolygonEndCap(verts, uvs, tris, frontProfile, frontCentroid, Vector3.back, radius, UvLogEndGrain);
        AddPolygonEndCap(verts, uvs, tris, backProfile, backCentroid, Vector3.forward, radius, UvLogEndGrain);

        return FinalizeMesh("WoodShed_LogSplitMesh", verts, uvs, tris);
    }

    private static void AddSplitFace(
        List<Vector3> verts,
        List<Vector2> uvs,
        List<int> tris,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Rect uvRect)
    {
        Vector3 edge = b - a;
        // Нормаль перпендикулярна ребру (a->b) в плоскости XY и смотрит в сторону раскрытия клина (вниз-вправо от центра).
        Vector3 normalA = new Vector3(edge.y, -edge.x, 0f).normalized;
        Vector3 mid = (a + b) * 0.5f;
        if (Vector3.Dot(normalA, -mid) > 0f)
        {
            normalA = -normalA;
        }

        AddQuad(verts, uvs, tris, a, b, c, d, normalA, uvRect);
    }

    private static void AddPolygonEndCap(
        List<Vector3> verts,
        List<Vector2> uvs,
        List<int> tris,
        Vector3[] ring,
        Vector3 center,
        Vector3 normal,
        float radius,
        Rect uvRect)
    {
        Vector2 uvCenter = uvRect.center;
        float uvHalfW = uvRect.width * 0.48f;
        float uvHalfH = uvRect.height * 0.48f;

        for (int i = 0; i < ring.Length; i++)
        {
            Vector3 p1 = ring[i];
            Vector3 p2 = ring[(i + 1) % ring.Length];

            Vector2 uv0 = uvCenter + new Vector2((center.x) / radius * uvHalfW, (center.y) / radius * uvHalfH);
            Vector2 uv1 = uvCenter + new Vector2((p1.x) / radius * uvHalfW, (p1.y) / radius * uvHalfH);
            Vector2 uv2 = uvCenter + new Vector2((p2.x) / radius * uvHalfW, (p2.y) / radius * uvHalfH);

            int baseIdx = verts.Count;
            verts.Add(center);
            verts.Add(p1);
            verts.Add(p2);
            uvs.Add(uv0);
            uvs.Add(uv1);
            uvs.Add(uv2);

            Vector3 cross = Vector3.Cross(p1 - center, p2 - center);
            if (Vector3.Dot(cross, normal) >= 0f)
            {
                tris.Add(baseIdx);
                tris.Add(baseIdx + 1);
                tris.Add(baseIdx + 2);
            }
            else
            {
                tris.Add(baseIdx);
                tris.Add(baseIdx + 2);
                tris.Add(baseIdx + 1);
            }
        }
    }

    private static void AddTaperedSideWall(
        List<Vector3> verts,
        List<Vector2> uvs,
        List<int> tris,
        float xMin,
        float xMax,
        float zFront,
        float zBack,
        float yBottom,
        float yTopFront,
        float yTopBack,
        Rect uvRect)
    {
        Vector3 flb = new Vector3(xMin, yBottom, zFront);
        Vector3 frb = new Vector3(xMax, yBottom, zFront);
        Vector3 flt = new Vector3(xMin, yTopFront, zFront);
        Vector3 frt = new Vector3(xMax, yTopFront, zFront);

        Vector3 blb = new Vector3(xMin, yBottom, zBack);
        Vector3 brb = new Vector3(xMax, yBottom, zBack);
        Vector3 blt = new Vector3(xMin, yTopBack, zBack);
        Vector3 brt = new Vector3(xMax, yTopBack, zBack);

        // Внешняя и внутренняя грани стенки (-X и +X).
        AddQuad(verts, uvs, tris, blb, flb, flt, blt, Vector3.left, uvRect);
        AddQuad(verts, uvs, tris, frb, brb, brt, frt, Vector3.right, uvRect);
        // Передний и задний торцы.
        AddQuad(verts, uvs, tris, flb, frb, frt, flt, Vector3.forward * -1f, uvRect);
        AddQuad(verts, uvs, tris, brb, blb, blt, brt, Vector3.forward, uvRect);
        // Верх и низ.
        AddQuad(verts, uvs, tris, flt, frt, brt, blt, Vector3.up, uvRect);
        AddQuad(verts, uvs, tris, blb, brb, frb, flb, Vector3.down, uvRect);
    }

    private static void AddSlopedRoofPlate(
        List<Vector3> verts,
        List<Vector2> uvs,
        List<int> tris,
        float xMin,
        float xMax,
        float zFront,
        float zBack,
        float yFrontBot,
        float yBackBot,
        float thickness,
        Rect topUv,
        Rect edgeUv)
    {
        float yFrontTop = yFrontBot + thickness;
        float yBackTop = yBackBot + thickness;

        Vector3 flb = new Vector3(xMin, yFrontBot, zFront);
        Vector3 frb = new Vector3(xMax, yFrontBot, zFront);
        Vector3 flt = new Vector3(xMin, yFrontTop, zFront);
        Vector3 frt = new Vector3(xMax, yFrontTop, zFront);

        Vector3 blb = new Vector3(xMin, yBackBot, zBack);
        Vector3 brb = new Vector3(xMax, yBackBot, zBack);
        Vector3 blt = new Vector3(xMin, yBackTop, zBack);
        Vector3 brt = new Vector3(xMax, yBackTop, zBack);

        AddQuad(verts, uvs, tris, flt, frt, brt, blt, Vector3.up, topUv);
        AddQuad(verts, uvs, tris, blb, brb, frb, flb, Vector3.down, edgeUv);
        AddQuad(verts, uvs, tris, flb, frb, frt, flt, Vector3.back, edgeUv);
        AddQuad(verts, uvs, tris, brb, blb, blt, brt, Vector3.forward, edgeUv);
        AddQuad(verts, uvs, tris, blb, flb, flt, blt, Vector3.left, edgeUv);
        AddQuad(verts, uvs, tris, frb, brb, brt, frt, Vector3.right, edgeUv);
    }

    private static void AddBox(
        List<Vector3> verts,
        List<Vector2> uvs,
        List<int> tris,
        Vector3 center,
        Vector3 size,
        Rect uvRect)
    {
        Vector3 h = size * 0.5f;
        Vector3 p000 = center + new Vector3(-h.x, -h.y, -h.z);
        Vector3 p100 = center + new Vector3(h.x, -h.y, -h.z);
        Vector3 p110 = center + new Vector3(h.x, h.y, -h.z);
        Vector3 p010 = center + new Vector3(-h.x, h.y, -h.z);

        Vector3 p001 = center + new Vector3(-h.x, -h.y, h.z);
        Vector3 p101 = center + new Vector3(h.x, -h.y, h.z);
        Vector3 p111 = center + new Vector3(h.x, h.y, h.z);
        Vector3 p011 = center + new Vector3(-h.x, h.y, h.z);

        AddQuad(verts, uvs, tris, p000, p100, p110, p010, Vector3.back, uvRect);
        AddQuad(verts, uvs, tris, p101, p001, p011, p111, Vector3.forward, uvRect);
        AddQuad(verts, uvs, tris, p001, p000, p010, p011, Vector3.left, uvRect);
        AddQuad(verts, uvs, tris, p100, p101, p111, p110, Vector3.right, uvRect);
        AddQuad(verts, uvs, tris, p010, p110, p111, p011, Vector3.up, uvRect);
        AddQuad(verts, uvs, tris, p001, p101, p100, p000, Vector3.down, uvRect);
    }

    private static void AddQuad(
        List<Vector3> verts,
        List<Vector2> uvs,
        List<int> tris,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 expectedOutwardNormal,
        Rect uvRect)
    {
        AddQuadRawUv(
            verts, uvs, tris, a, b, c, d, expectedOutwardNormal,
            new Vector2(uvRect.xMin, uvRect.yMin),
            new Vector2(uvRect.xMax, uvRect.yMin),
            new Vector2(uvRect.xMax, uvRect.yMax),
            new Vector2(uvRect.xMin, uvRect.yMax));
    }

    private static void AddQuadRawUv(
        List<Vector3> verts,
        List<Vector2> uvs,
        List<int> tris,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 expectedOutwardNormal,
        Vector2 uvA,
        Vector2 uvB,
        Vector2 uvC,
        Vector2 uvD)
    {
        int i0 = verts.Count;
        verts.Add(a);
        verts.Add(b);
        verts.Add(c);
        verts.Add(d);

        uvs.Add(uvA);
        uvs.Add(uvB);
        uvs.Add(uvC);
        uvs.Add(uvD);

        Vector3 cross = Vector3.Cross(b - a, c - a);
        if (Vector3.Dot(cross, expectedOutwardNormal) >= 0f)
        {
            tris.Add(i0);
            tris.Add(i0 + 1);
            tris.Add(i0 + 2);
            tris.Add(i0);
            tris.Add(i0 + 2);
            tris.Add(i0 + 3);
        }
        else
        {
            tris.Add(i0);
            tris.Add(i0 + 2);
            tris.Add(i0 + 1);
            tris.Add(i0);
            tris.Add(i0 + 3);
            tris.Add(i0 + 2);
        }
    }

    private static Mesh FinalizeMesh(string name, List<Vector3> verts, List<Vector2> uvs, List<int> tris)
    {
        Mesh mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Rect PxRect(int xMin, int yMin, int xMax, int yMax, float insetPx)
    {
        return new Rect(
            (xMin + insetPx) / AtlasSize,
            (yMin + insetPx) / AtlasSize,
            (xMax - xMin - insetPx * 2f) / AtlasSize,
            (yMax - yMin - insetPx * 2f) / AtlasSize);
    }

    private static void SetPixel(Color32[] pixels, int x, int y, Color32 color)
    {
        pixels[y * AtlasSize + x] = color;
    }

    private static Color32 Hex(uint rgb)
    {
        return new Color32(
            (byte)((rgb >> 16) & 0xFF),
            (byte)((rgb >> 8) & 0xFF),
            (byte)(rgb & 0xFF),
            255);
    }

    private static Color32 Jitter(Color32 baseColor, System.Random rng, int delta)
    {
        int r = Mathf.Clamp(baseColor.r + rng.Next(-delta, delta + 1), 0, 255);
        int g = Mathf.Clamp(baseColor.g + rng.Next(-delta, delta + 1), 0, 255);
        int b = Mathf.Clamp(baseColor.b + rng.Next(-delta, delta + 1), 0, 255);
        return new Color32((byte)r, (byte)g, (byte)b, baseColor.a);
    }
}

/// <summary>
/// Визуал дровника: металлическая коробка с глухими боковыми стенками и открытыми
/// передней и задней сторонами, внутри которой поштучно появляются 0..6 поленьев.
/// </summary>
[DisallowMultipleComponent]
public sealed class WoodShedVisual : MonoBehaviour
{
    private readonly struct LogPose
    {
        public readonly Vector3 LocalPosition;
        public readonly Vector3 LocalEuler;
        public readonly bool Split;

        public LogPose(Vector3 pos, Vector3 euler, bool split)
        {
            LocalPosition = pos;
            LocalEuler = euler;
            Split = split;
        }
    }

    private static readonly LogPose[] LogPoses =
    {
        // Нижний ряд (y ≈ 0.16)
        new LogPose(new Vector3(-0.37f, 0.155f, -0.04f), new Vector3(0f, 2.5f, 22f), split: true),
        new LogPose(new Vector3(0.00f, 0.160f, -0.02f), new Vector3(0f, -1.8f, 10f), split: false),
        new LogPose(new Vector3(0.37f, 0.155f, -0.05f), new Vector3(0f, -2.2f, -35f), split: true),
        // Верхний ряд (y ≈ 0.43..0.45)
        new LogPose(new Vector3(-0.34f, 0.430f, -0.03f), new Vector3(0f, -2.0f, 135f), split: false),
        new LogPose(new Vector3(0.01f, 0.445f, -0.05f), new Vector3(0f, 2.2f, 40f), split: true),
        new LogPose(new Vector3(0.35f, 0.430f, -0.02f), new Vector3(0f, 1.6f, -95f), split: false),
    };

    private readonly GameObject[] logObjects = new GameObject[StoryDirector.MaxWoodShed];
    private StoryDirector boundDirector;

    /// <summary>Гарантирует компонент и актуальный меш/брёвна на объекте дровника.</summary>
    public static WoodShedVisual Setup(GameObject target)
    {
        if (target == null)
        {
            return null;
        }

        target.transform.localScale = Vector3.one;
        if (!target.TryGetComponent(out WoodShedVisual visual))
        {
            visual = target.AddComponent<WoodShedVisual>();
        }

        visual.Rebuild();
        visual.SyncWithDirector();
        return visual;
    }

    private void Awake()
    {
        Rebuild();
    }

    private void OnEnable()
    {
        BindDirector();
        SyncWithDirector();
    }

    private void OnDisable()
    {
        UnbindDirector();
    }

    private void OnDestroy()
    {
        UnbindDirector();
    }

    private void Update()
    {
        if (boundDirector != StoryDirector.Instance)
        {
            BindDirector();
            SyncWithDirector();
        }
    }

    /// <summary>Пересобирает меш коробки, коллайдер и 6 дочерних поленьев.</summary>
    public void Rebuild()
    {
        WoodShedAssets.GetOrCreate(
            out Mesh frameMesh,
            out Mesh logRoundMesh,
            out Mesh logSplitMesh,
            out Material shedMaterial);

        transform.localScale = Vector3.one;

        if (!TryGetComponent(out MeshFilter frameFilter))
        {
            frameFilter = gameObject.AddComponent<MeshFilter>();
        }
        frameFilter.sharedMesh = frameMesh;

        if (!TryGetComponent(out MeshRenderer frameRenderer))
        {
            frameRenderer = gameObject.AddComponent<MeshRenderer>();
        }
        frameRenderer.sharedMaterial = shedMaterial;

        if (!TryGetComponent(out BoxCollider boxCollider))
        {
            boxCollider = gameObject.AddComponent<BoxCollider>();
        }
        boxCollider.center = new Vector3(0f, 0.39f, -0.03f);
        boxCollider.size = new Vector3(1.36f, 0.98f, 0.62f);

        for (int i = 0; i < LogPoses.Length; i++)
        {
            string childName = $"Log_{i}";
            Transform existing = transform.Find(childName);
            GameObject logGo = existing != null ? existing.gameObject : new GameObject(childName);
            if (existing == null)
            {
                logGo.transform.SetParent(transform, false);
            }

            logGo.layer = gameObject.layer;

            if (logGo.TryGetComponent(out Collider extraCollider))
            {
                Destroy(extraCollider);
            }

            if (!logGo.TryGetComponent(out MeshFilter logFilter))
            {
                logFilter = logGo.AddComponent<MeshFilter>();
            }
            LogPose pose = LogPoses[i];
            logFilter.sharedMesh = pose.Split ? logSplitMesh : logRoundMesh;

            if (!logGo.TryGetComponent(out MeshRenderer logRenderer))
            {
                logRenderer = logGo.AddComponent<MeshRenderer>();
            }
            logRenderer.sharedMaterial = shedMaterial;

            logGo.transform.localPosition = pose.LocalPosition;
            logGo.transform.localRotation = Quaternion.Euler(pose.LocalEuler);
            logGo.transform.localScale = Vector3.one;
            logObjects[i] = logGo;
        }

        if (TryGetComponent(out ProximityInteractable proximity))
        {
            proximity.RefreshBounds();
        }
    }

    /// <summary>Синхронизирует количество видимых поленьев с StoryDirector.</summary>
    public void SyncWithDirector()
    {
        int count = StoryDirector.Instance != null ? StoryDirector.Instance.WoodShedCount : 0;
        SetVisibleLogs(count);
    }

    /// <summary>Показывает первые count поленьев (0..6) внутри дровника.</summary>
    public void SetVisibleLogs(int count)
    {
        int clamped = Mathf.Clamp(count, 0, StoryDirector.MaxWoodShed);
        for (int i = 0; i < logObjects.Length; i++)
        {
            if (logObjects[i] != null)
            {
                logObjects[i].SetActive(i < clamped);
            }
        }
    }

    private void BindDirector()
    {
        StoryDirector current = StoryDirector.Instance;
        if (boundDirector == current)
        {
            return;
        }

        UnbindDirector();
        boundDirector = current;
        if (boundDirector != null)
        {
            boundDirector.WoodShedChanged += SetVisibleLogs;
        }
    }

    private void UnbindDirector()
    {
        if (boundDirector != null)
        {
            boundDirector.WoodShedChanged -= SetVisibleLogs;
            boundDirector = null;
        }
    }
}
