using System;
using System.Collections;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Контроллер плавного затемнения для переходов между сценами и меню.
/// Использует CanvasGroup для управления прозрачностью и блокировкой ввода.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasGroup))]
[AddComponentMenu("Snowpaw/UI/Scene Transition Fade")]
public sealed class SceneTransitionFade : MonoBehaviour
{
    [Header("Настройки затемнения")]
    [SerializeField] private float fadeDuration = 0.5f;
    [SerializeField] private AnimationCurve fadeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] private bool startFadedOut = false;
    
    [Header("Ссылки")]
    [SerializeField] private CanvasGroup canvasGroup;
    
    private CancellationTokenSource fadeCancellationToken;
    private bool isFading;
    
    public float CurrentAlpha => canvasGroup != null ? canvasGroup.alpha : 0f;
    public bool IsFading => isFading;
    
    private void Awake()
    {
        if (canvasGroup == null)
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }
        
        if (canvasGroup == null)
        {
            Debug.LogError("[SceneTransitionFade] CanvasGroup не найден!", this);
            enabled = false;
            return;
        }
        
        // Настраиваем начальное состояние
        if (startFadedOut)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = false;
        }
        else
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.interactable = false;
        }
    }
    
    private void OnDestroy()
    {
        CancelCurrentFade();
    }
    
    private void OnDisable()
    {
        CancelCurrentFade();
    }
    
    /// <summary>Запускает плавное затемнение (переход от прозрачного к непрозрачному).</summary>
    public void FadeOut(Action onComplete = null)
    {
        FadeTo(1f, onComplete);
    }
    
    /// <summary>Запускает плавное появление (переход от непрозрачного к прозрачному).</summary>
    public void FadeIn(Action onComplete = null)
    {
        FadeTo(0f, onComplete);
    }
    
    /// <summary>Запускает плавное изменение прозрачности до указанного значения.</summary>
    public void FadeTo(float targetAlpha, Action onComplete = null)
    {
        if (canvasGroup == null || Mathf.Approximately(canvasGroup.alpha, targetAlpha))
        {
            onComplete?.Invoke();
            return;
        }
        
        CancelCurrentFade();
        StartCoroutine(FadeRoutine(targetAlpha, onComplete));
    }
    
    /// <summary>Мгновенно устанавливает прозрачность без анимации.</summary>
    public void SetAlphaImmediate(float alpha)
    {
        CancelCurrentFade();
        
        if (canvasGroup != null)
        {
            canvasGroup.alpha = Mathf.Clamp01(alpha);
            UpdateRaycastBlocking();
        }
    }
    
    /// <summary>Запускает последовательность: затемнение → действие → появление.</summary>
    public void FadeOutIn(Action middleAction)
    {
        CancelCurrentFade();
        StartCoroutine(FadeOutInRoutine(middleAction));
    }
    
    private IEnumerator FadeRoutine(float targetAlpha, Action onComplete)
    {
        isFading = true;
        fadeCancellationToken = new CancellationTokenSource();
        
        float startAlpha = canvasGroup.alpha;
        float startTime = Time.unscaledTime;
        float duration = Mathf.Max(0.01f, fadeDuration);
        
        // Включаем блокировку ввода во время затемнения
        if (targetAlpha > 0.5f)
        {
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = false;
        }
        
        while (Time.unscaledTime - startTime < duration)
        {
            if (fadeCancellationToken.IsCancellationRequested)
            {
                yield break;
            }
            
            float t = (Time.unscaledTime - startTime) / duration;
            float curveT = fadeCurve.Evaluate(t);
            canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, curveT);
            
            yield return null;
        }
        
        canvasGroup.alpha = targetAlpha;
        UpdateRaycastBlocking();
        
        isFading = false;
        fadeCancellationToken = null;
        
        onComplete?.Invoke();
    }
    
    private IEnumerator FadeOutInRoutine(Action middleAction)
    {
        // Затемнение
        yield return StartCoroutine(FadeRoutine(1f, null));
        
        // Действие в середине
        middleAction?.Invoke();
        
        // Появление
        yield return StartCoroutine(FadeRoutine(0f, null));
    }
    
    private void UpdateRaycastBlocking()
    {
        if (canvasGroup != null)
        {
            // Блокируем ввод только если достаточно непрозрачны
            canvasGroup.blocksRaycasts = canvasGroup.alpha > 0.5f;
            canvasGroup.interactable = false; // Никогда не делаем интерактивным
        }
    }
    
    private void CancelCurrentFade()
    {
        if (fadeCancellationToken != null)
        {
            fadeCancellationToken.Cancel();
            fadeCancellationToken.Dispose();
            fadeCancellationToken = null;
        }
        
        isFading = false;
        StopAllCoroutines();
    }
    
    /// <summary>Проверяет, активно ли затемнение, и завершает его при необходимости.</summary>
    public bool TryCompleteFade()
    {
        if (!isFading || canvasGroup == null) return false;
        
        CancelCurrentFade();
        UpdateRaycastBlocking();
        return true;
    }
    
#if UNITY_EDITOR
    private void OnValidate()
    {
        if (canvasGroup == null)
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }
        
        if (fadeDuration < 0f)
        {
            fadeDuration = 0f;
        }
    }
#endif
    
    // Added comment to force recompile
}