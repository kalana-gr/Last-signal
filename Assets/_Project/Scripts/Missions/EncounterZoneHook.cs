using System.Collections;
using System.Collections.Generic;
using LastSignal.Audio;
using LastSignal.Combat;
using LastSignal.UI;
using UnityEngine;
using UnityEngine.Events;

namespace LastSignal.Missions
{
    /// <summary>
    /// Active Phase 7 combat encounter controller placed in each enemy arena (Building 2 Wolf,
    /// Cave 1 Pack, Cave 2 Bear, SS Horizon Werewolf, Nuclear Lab Subject Zero).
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
        [SerializeField] private CreatureAI[] encounterCreatures;
        [SerializeField] private Vector3 checkpointPos;
        [SerializeField] private float checkpointYaw;

        private readonly HashSet<CreatureAI> _defeated = new HashSet<CreatureAI>();

        public UnityEvent OnEncounterTriggered = new UnityEvent();
        public UnityEvent OnEncounterCleared = new UnityEvent();

        public string EncounterId => encounterId;
        public string DisplayName => displayName;
        public bool RequireCombatClear => requireCombatClear;
        public bool IsTriggered => isTriggered;
        public bool IsCleared => isCleared;
        public Transform[] EnemySpawnPoints => enemySpawnPoints;
        public CreatureAI[] EncounterCreatures => encounterCreatures;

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

        public void ConfigureCombat(
            string id,
            string title,
            string subtitle,
            bool combatClearRequired,
            Transform[] spawnPoints,
            CreatureAI[] creatures,
            Vector3 safeCheckpointPos,
            float safeCheckpointYaw)
        {
            Configure(id, title, subtitle, combatClearRequired, spawnPoints);
            encounterCreatures = creatures;
            checkpointPos = safeCheckpointPos;
            checkpointYaw = safeCheckpointYaw;
        }

        private void Reset()
        {
            Collider col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (isTriggered || other == null || !other.CompareTag("Player")) return;
            TriggerEncounter();
        }

        public void ForceTriggerFromCombat()
        {
            if (!isTriggered)
            {
                TriggerEncounter();
            }
        }

        private void TriggerEncounter()
        {
            isTriggered = true;
            PlaySuspenseSting();

            if (!string.IsNullOrEmpty(suspenseSubtitle) && SurvivalHUD.Instance != null)
            {
                SurvivalHUD.Instance.ShowSubtitle(suspenseSubtitle, 4.5f);
            }

            if (checkpointPos.sqrMagnitude > 1f)
            {
                SurvivalHUD.Instance?.SetCheckpoint(checkpointPos, checkpointYaw);
            }

            OnEncounterTriggered?.Invoke();

            if (!requireCombatClear || encounterCreatures == null || encounterCreatures.Length == 0)
            {
                StartCoroutine(AutoResolveRoutine());
                return;
            }

            for (int i = 0; i < encounterCreatures.Length; i++)
            {
                if (encounterCreatures[i] != null)
                {
                    encounterCreatures[i].ActivateFromEncounter();
                }
            }
        }

        public void NotifyCreatureDied(CreatureAI creature)
        {
            if (isCleared || creature == null) return;
            _defeated.Add(creature);

            if (encounterCreatures == null || encounterCreatures.Length == 0)
            {
                MarkEncounterCleared();
                return;
            }

            int total = 0;
            for (int i = 0; i < encounterCreatures.Length; i++)
            {
                if (encounterCreatures[i] != null) total++;
            }

            if (_defeated.Count >= total)
            {
                MarkEncounterCleared();
            }
        }

        public void ResetIfUncleared()
        {
            if (isCleared) return;
            isTriggered = false;
            _defeated.Clear();
            if (encounterCreatures != null)
            {
                for (int i = 0; i < encounterCreatures.Length; i++)
                {
                    if (encounterCreatures[i] != null)
                    {
                        encounterCreatures[i].ResetCreature();
                    }
                }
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
            if (requireCombatClear)
            {
                SurvivalHUD.Instance?.ShowToast($"AREA SECURED \u2014 {displayName.ToUpperInvariant()}", 3.5f);
            }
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
            float vol = AudioManager.Instance != null ? AudioManager.Instance.SFXVolume * 0.55f : 0.55f;
            if (vol > 0.01f) AudioSource.PlayClipAtPoint(clip, transform.position, vol);
        }
    }
}
