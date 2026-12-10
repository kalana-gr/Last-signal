using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LastSignal.UI
{
    /// <summary>
    /// Brief, skippable opening prologue card in KoraAtoll.unity introducing Dr. Chris Mercer,
    /// Flight Aegis-4, and the objective to reach high ground and broadcast an SOS.
    /// </summary>
    public class PrologueIntroUI : MonoBehaviour
    {
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Text headerText;
        [SerializeField] private Text bodyText;
        [SerializeField] private Text skipHintText;
        [SerializeField] private float autoFadeDelay = 6.0f;
        [SerializeField] private float fadeOutDuration = 1.0f;

        private float _elapsed;
        private float _fadeTimer;
        private bool _fading;

        public bool IsOpen { get; private set; }

        public event Action OnPrologueCompleted;

        private void Awake()
        {
            IsOpen = gameObject.activeSelf;
            if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup != null && IsOpen) canvasGroup.alpha = 1f;
        }

        private void Update()
        {
            if (!IsOpen) return;

            if (!_fading)
            {
                _elapsed += Time.unscaledDeltaTime;

                bool skipKey = Keyboard.current != null &&
                               (Keyboard.current.spaceKey.wasPressedThisFrame ||
                                Keyboard.current.escapeKey.wasPressedThisFrame ||
                                Keyboard.current.enterKey.wasPressedThisFrame);
                bool skipClick = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && _elapsed > 0.25f;

                if (skipKey || skipClick || _elapsed >= autoFadeDelay)
                {
                    StartFadeOut();
                }
            }
            else
            {
                _fadeTimer += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(_fadeTimer / Mathf.Max(0.1f, fadeOutDuration));
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = 1f - u;
                }
                if (u >= 1f)
                {
                    FinishPrologue();
                }
            }
        }

        public void RequestSkip()
        {
            if (!IsOpen || _fading) return;
            StartFadeOut();
        }

        private void StartFadeOut()
        {
            _fading = true;
            _fadeTimer = 0f;
        }

        private void FinishPrologue()
        {
            IsOpen = false;
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            gameObject.SetActive(false);
            SurvivalHUD.Instance?.SyncPauseStateFromModals();
            OnPrologueCompleted?.Invoke();
        }
    }
}
