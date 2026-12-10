using System;
using System.Collections;
using LastSignal.Audio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LastSignal.UI
{
    /// <summary>
    /// Dark obsidian-and-amber 4-digit security keypad modal supporting mouse clicks and keyboard digits.
    /// </summary>
    public class KeypadUI : MonoBehaviour
    {
        [SerializeField] private GameObject rootPanel;
        [SerializeField] private Text titleText;
        [SerializeField] private Text hintText;
        [SerializeField] private Text codeDisplayText;
        [SerializeField] private Text statusText;
        [SerializeField] private Button[] digitButtons; // 0..9
        [SerializeField] private Button clearButton;
        [SerializeField] private Button enterButton;
        [SerializeField] private Button closeButton;

        private string _expectedPin = "4295";
        private string _entered = string.Empty;
        private Action _onSuccess;
        private bool _lockedOut;
        private Coroutine _feedbackRoutine;

        public bool IsOpen => rootPanel != null && rootPanel.activeSelf;

        private void Awake()
        {
            if (digitButtons != null)
            {
                for (int i = 0; i < digitButtons.Length; i++)
                {
                    if (digitButtons[i] == null) continue;
                    int digit = i;
                    digitButtons[i].onClick.AddListener(() => AppendDigit(digit));
                }
            }
            if (clearButton != null) clearButton.onClick.AddListener(ClearCode);
            if (enterButton != null) enterButton.onClick.AddListener(SubmitCode);
            if (closeButton != null) closeButton.onClick.AddListener(Close);

            if (rootPanel != null) rootPanel.SetActive(false);
        }

        private void Update()
        {
            if (!IsOpen || _lockedOut || Keyboard.current == null) return;

            for (int d = 0; d <= 9; d++)
            {
                Key topKey = Key.Digit0 + d;
                Key padKey = Key.Numpad0 + d;
                if (Keyboard.current[topKey].wasPressedThisFrame || Keyboard.current[padKey].wasPressedThisFrame)
                {
                    AppendDigit(d);
                    return;
                }
            }

            if (Keyboard.current.backspaceKey.wasPressedThisFrame && _entered.Length > 0)
            {
                _entered = _entered.Substring(0, _entered.Length - 1);
                AudioManager.Instance?.PlaySfx2D(SfxId.KeypadBeep, 0.55f, 0.92f, 0.98f);
                RefreshDisplay();
            }
            else if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame)
            {
                SubmitCode();
            }
        }

        public void Open(string title, string hint, string expectedPin, Action onSuccess)
        {
            if (rootPanel == null) return;
            if (_feedbackRoutine != null)
            {
                StopCoroutine(_feedbackRoutine);
                _feedbackRoutine = null;
            }

            _expectedPin = expectedPin ?? "0000";
            _onSuccess = onSuccess;
            _entered = string.Empty;
            _lockedOut = false;

            if (titleText != null) titleText.text = string.IsNullOrEmpty(title) ? "SECURITY KEYPAD" : title.ToUpperInvariant();
            if (hintText != null) hintText.text = hint ?? string.Empty;
            SetStatus("ENTER 4-DIGIT ACCESS CODE", new Color(0.75f, 0.80f, 0.85f, 1f));
            RefreshDisplay();

            rootPanel.SetActive(true);
            SurvivalHUD.Instance?.SyncPauseStateFromModals();
        }

        public void Close()
        {
            if (_feedbackRoutine != null)
            {
                StopCoroutine(_feedbackRoutine);
                _feedbackRoutine = null;
            }
            _lockedOut = false;
            _onSuccess = null;
            if (rootPanel != null) rootPanel.SetActive(false);
            SurvivalHUD.Instance?.SyncPauseStateFromModals();
        }

        public void AppendDigit(int digit)
        {
            if (!IsOpen || _lockedOut) return;
            if (_entered.Length >= _expectedPin.Length) return;

            _entered += digit.ToString();
            AudioManager.Instance?.PlaySfx2D(SfxId.KeypadBeep, 0.58f, 0.97f, 1.04f);
            RefreshDisplay();
        }

        public void ClearCode()
        {
            if (!IsOpen || _lockedOut) return;
            _entered = string.Empty;
            AudioManager.Instance?.PlaySfx2D(SfxId.KeypadBeep, 0.50f, 0.85f, 0.92f);
            SetStatus("CODE CLEARED", new Color(0.84f, 0.62f, 0.18f, 1f));
            RefreshDisplay();
        }

        public void SubmitCode()
        {
            if (!IsOpen || _lockedOut) return;

            if (_entered == _expectedPin)
            {
                _lockedOut = true;
                AudioManager.Instance?.PlaySfx2D(SfxId.KeypadGranted, 0.72f);
                SetStatus("ACCESS GRANTED", new Color(0.24f, 0.92f, 0.44f, 1f));
                _feedbackRoutine = StartCoroutine(AcceptRoutine());
            }
            else
            {
                _lockedOut = true;
                AudioManager.Instance?.PlaySfx2D(SfxId.KeypadDenied, 0.72f);
                SetStatus("ACCESS DENIED", new Color(0.95f, 0.24f, 0.22f, 1f));
                _feedbackRoutine = StartCoroutine(RejectRoutine());
            }
        }

        private IEnumerator AcceptRoutine()
        {
            yield return new WaitForSecondsRealtime(0.55f);
            Action callback = _onSuccess;
            _onSuccess = null;
            _lockedOut = false;
            if (rootPanel != null) rootPanel.SetActive(false);
            SurvivalHUD.Instance?.SyncPauseStateFromModals();
            callback?.Invoke();
            _feedbackRoutine = null;
        }

        private IEnumerator RejectRoutine()
        {
            yield return new WaitForSecondsRealtime(0.70f);
            _entered = string.Empty;
            _lockedOut = false;
            SetStatus("TRY AGAIN", new Color(0.86f, 0.62f, 0.20f, 1f));
            RefreshDisplay();
            _feedbackRoutine = null;
        }

        private void RefreshDisplay()
        {
            if (codeDisplayText == null) return;
            int len = Mathf.Max(4, _expectedPin.Length);
            char[] slots = new char[len];
            for (int i = 0; i < len; i++)
            {
                slots[i] = i < _entered.Length ? _entered[i] : '_';
            }
            codeDisplayText.text = string.Join("  ", slots);
        }

        private void SetStatus(string msg, Color col)
        {
            if (statusText == null) return;
            statusText.text = msg;
            statusText.color = col;
        }
    }
}
