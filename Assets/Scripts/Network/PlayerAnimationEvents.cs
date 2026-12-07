using UnityEngine;

/// <summary>
/// Принимает встроенные события анимаций Starter Assets (OnFootstep, OnLand),
/// чтобы в консоли не появлялись предупреждения об отсутствии получателя.
/// </summary>
public class PlayerAnimationEvents : MonoBehaviour
{
    public void OnFootstep(AnimationEvent animationEvent)
    {
        // Сюда можно добавить проигрывание звука шагов
    }

    public void OnLand(AnimationEvent animationEvent)
    {
        // Сюда можно добавить проигрывание звука приземления
    }
}
