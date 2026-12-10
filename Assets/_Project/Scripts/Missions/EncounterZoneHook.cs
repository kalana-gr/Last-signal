using System.Collections;
using LastSignal.UI;
using UnityEngine;
using UnityEngine.Events;

namespace LastSignal.Missions
{
    /// <summary>
    /// Lightweight Phase 7 combat encounter hook placed in enemy arenas (Bldg 2 Wolf, Cave 1 Pack,
    /// Cave 2 Bear, SS Horizon Reaver, Nuclear Lab Subject Zero).
    /// Auto-resolves after a brief atmospheric suspense cue when requireCombatClear == false.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class EncounterZoneHook : MonoBehaviour
    {
        [SerializeField] private string encounterId;
        [SerializeField] private string displayName;
        [SerializeField] private string suspenseSubtitle;
        [SerializeField] private bool requireCombatClear;
        [SerializeField] private bool isTriggered;
        [SerializeField] private bool isCleared;
        [SerializeField] private Transform[] enemySpawnPoints;

        public UnityEvent OnEncounterTriggered = new UnityEvent();
        public UnityEvent OnEncounterCleared = new UnityEvent();

        public string EncounterId => encounterId;
        public string DisplayName => displayName;
        public bool IsTriggered => isTriggered;
        public bool IsCleared => isCleared;
        public Transform[] EnemySpawnPoints => enemySpawnPoints;

        public void Configure(
            string id,
            string title,
            string subtitle,
            bool combatClearRequired,
            Transform[] spawnPoints)
        {
            encounterId = id;
            displayName = title;
            suspenseSubtitle = subtitle;
            requireCombatClear = combatClearRequired;
            enemySpawnPoints = spawnPoints;
            Collider col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void Reset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (isTriggered || other == null || !other.CompareTag("Player")) return;

            isTriggered = true;
            PlaySuspenseSting();

            if (!string.IsNullOrEmpty(suspenseSubtitle) && SurvivalHUD.Instance != null)
            {
                SurvivalHUD.Instance.ShowSubtitle(suspenseSubtitle, 4.5f);
            }

            OnEncounterTriggered?.Invoke();

            if (!requireCombatClear)
            {
                StartCoroutine(AutoResolveRoutine());
            }
        }

        private IEnumerator AutoResolveRoutine()
        {
            yield return new WaitForSeconds(2.0f);
            MarkEncounterCleared();
        }

        public void MarkEncounterCleared()
        {
            if (isCleared) return;
            isCleared = true;
            OnEncounterCleared?.Invoke();
            MissionManager.Instance?.NotifyEncounterCleared(encounterId);
        }

        private void PlaySuspenseSting()
        {
            const int sampleRate = 22050;
            const float duration = 0.65f;
            int samples = Mathf.RoundToInt(sampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)sampleRate;
                float env = Mathf.Sin(Mathf.PI * (i / (float)samples));
                float low = Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.45f;
                float sub = Mathf.Sin(2f * Mathf.PI * 87f * t) * 0.28f;
                data[i] = (low + sub) * env * 0.35f;
            }

            AudioClip clip = AudioClip.Create("SuspenseSting", samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            AudioSource.PlayClipAtPoint(clip, transform.position, 0.55f);
        }
    }
}
