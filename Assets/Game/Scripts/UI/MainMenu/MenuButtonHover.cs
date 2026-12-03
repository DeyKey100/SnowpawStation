using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Сообщает о наведении курсора на кнопку меню, чтобы главное меню могло проиграть звук.
/// Реализует интерфейс напрямую: не добавляет EventTrigger и ничего не оставляет в сцене при выходе.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Selectable))]
[AddComponentMenu("Snowpaw/UI/Menu Button Hover")]
public sealed class MenuButtonHover : MonoBehaviour, IPointerEnterHandler
{
    public event Action<Button> Hovered;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
        if (button == null) { enabled = false; }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        Hovered?.Invoke(button);
    }
}
