using System;
using UnityEngine;
using TMPro;

/// <summary>
/// Строчная переключающая «кнопка» настроек: рядом с Button держит текст состояния ВКЛ/ВЫКЛ.
/// Не требует спрайтов Toggle, поэтому одинаково работает в редакторе и в любом билде.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Snowpaw/UI/Menu Toggle Row")]
public sealed class MenuToggleRow : MonoBehaviour
{
    [SerializeField] private TMP_Text onLabel;
    [SerializeField] private TMP_Text offLabel;
    [SerializeField] private bool isOn;

    /// <summary>Кнопка нажата пользователем (мышь, клавиатура, геймпад).</summary>
    public event Action Clicked;

    /// <summary>Состояние переключилось нажатием пользователя.</summary>
    public event Action<bool> ValueChanged;

    public bool IsOn => isOn;

    public void Configure(TMP_Text on, TMP_Text off, bool value)
    {
        onLabel = on;
        offLabel = off;
        isOn = value;
        RefreshLabel();
    }

    /// <summary>Состояние извне (звук, экран): без событий, чтобы не зациклить изменения.</summary>
    public void SetIsOnWithoutNotify(bool value)
    {
        isOn = value;
        RefreshLabel();
    }

    public void SetIsOn(bool value)
    {
        if (isOn == value) { return; }

        isOn = value;
        RefreshLabel();
        ValueChanged?.Invoke(isOn);
    }

    public void Toggle()
    {
        SetIsOn(!isOn);
        Clicked?.Invoke();
    }

    private void RefreshLabel()
    {
        if (onLabel != null) { onLabel.gameObject.SetActive(isOn); }
        if (offLabel != null) { offLabel.gameObject.SetActive(!isOn); }
    }
}
