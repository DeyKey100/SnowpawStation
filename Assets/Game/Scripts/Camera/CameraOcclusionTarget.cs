using System;
using UnityEngine;

/// <summary>
/// Дополнительные настройки поведения объекта при перекрытии камеры игрока:
/// позволяет полностью исключить объект из затемнения/прозрачности (например, землю)
/// или связать с ним соседние рендереры (например, светильники под навесом заправки).
/// </summary>
[DisallowMultipleComponent]
public sealed class CameraOcclusionTarget : MonoBehaviour
{
    [SerializeField, Tooltip("Если включено, объект никогда не становится прозрачным при перекрытии камеры.")]
    private bool ignoreOcclusion;

    [SerializeField, Tooltip("Дополнительные рендереры, которые должны становиться прозрачными вместе с этим объектом.")]
    private Renderer[] extraRenderers = Array.Empty<Renderer>();

    public bool IgnoreOcclusion => ignoreOcclusion;
    public Renderer[] ExtraRenderers => extraRenderers;

    public void Configure(bool ignore, params Renderer[] linked)
    {
        ignoreOcclusion = ignore;
        extraRenderers = linked ?? Array.Empty<Renderer>();
    }
}
