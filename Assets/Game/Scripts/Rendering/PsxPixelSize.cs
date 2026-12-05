using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Zimennik.BayerDither;

/// <summary>
/// Крупность пикселя PS1-эффекта (BayerDitherFeature.pixelSize). Живёт не в
/// материале, а в renderer feature: пока открыт дневник-меню картинка крупнее,
/// в игре возвращается обычная сетка.
/// </summary>
public static class PsxPixelSize
{
    /// <summary>Дневник-меню: страницы читаются как пиксельный кадр.</summary>
    public const int Menu = 2;

    /// <summary>Игра: обычная крупность кадра.</summary>
    public const int Game = 7;

    private static BayerDitherFeature[] features;

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        features = null;
    }


    /// <summary>Ставит новый размер пикселя во все найденные фичи.</summary>
    public static void Apply(int pixelSize, bool verbose = false)
    {
        BayerDitherFeature[] all = FindAll();
        int clamped = Mathf.Clamp(pixelSize, 1, 8);
        for (int i = 0; i < all.Length; i++)
        {
            all[i].settings.pixelSize = clamped;
        }

        if (verbose)
        {
            Debug.Log($"[Snowpaw Station] PS1: pixelSize = {clamped} ({all.Length} фич).");
        }
    }

    /// <summary>Текущий размер пикселя (для логов и проверок).</summary>
    public static int Current()
    {
        BayerDitherFeature[] all = FindAll();
        return all.Length > 0 ? all[0].settings.pixelSize : 0;
    }

    private static BayerDitherFeature[] FindAll()
    {
        if (features != null)
        {
            return features;
        }

        List<BayerDitherFeature> found = new List<BayerDitherFeature>();
        UniversalRenderPipelineAsset asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (asset != null)
        {
            ScriptableRendererData[] renderers = ReadRendererData(asset);
            if (renderers != null)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    ScriptableRendererData data = renderers[i];
                    if (data == null)
                    {
                        continue;
                    }

                    foreach (ScriptableRendererFeature feature in data.rendererFeatures)
                    {
                        if (feature is BayerDitherFeature dither)
                        {
                            found.Add(dither);
                        }
                    }
                }
            }
        }

        if (found.Count == 0)
        {
            Debug.LogWarning("[Snowpaw Station] PS1: BayerDitherFeature не найдена — pixelSize не меняется.");
        }

        features = found.ToArray();
        return features;
    }

    /// <summary>
    /// Список renderer data URP-ассета. Свойство <c>rendererDataList</c> отдаёт
    /// ReadOnlySpan, и боксинг через рефлексию падает, поэтому читаем массив поле.
    /// </summary>
    private static ScriptableRendererData[] ReadRendererData(UniversalRenderPipelineAsset asset)
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        FieldInfo field = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", Flags);
        if (field != null && field.GetValue(asset) is ScriptableRendererData[] viaField)
        {
            return viaField;
        }

        FieldInfo fallback = typeof(UniversalRenderPipelineAsset).GetField("m_RendererData", Flags);
        return fallback != null ? fallback.GetValue(asset) as ScriptableRendererData[] : null;
    }
}
