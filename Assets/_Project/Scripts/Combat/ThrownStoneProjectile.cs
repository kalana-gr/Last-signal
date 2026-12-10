using LastSignal.UI;
using UnityEngine;

namespace LastSignal.Combat
{
    /// <summary>
    /// Swept SphereCast volcanic stone projectile thrown via [G] or unarmed Left-Click.
    /// Deals 25 damage (1-hit kill for Jungle Rabbits & Tropical Birds).
    /// </summary>
    public class ThrownStoneProjectile : MonoBehaviour
    {
        [SerializeField] private float gravity = -11.5f;
        [SerializeField] private float hitRadius = 0.14f;
        [SerializeField] private float maxLifetime = 2.8f;

        private Vector3 _velocity;
        private GameObject _owner;
        private float _damage = 25f;
        private float _age;
        private bool _launched;

        public void Launch(Vector3 initialVelocity, GameObject owner, float damage = 25f)
        {
            _velocity = initialVelocity;
            _owner = owner;
            _damage = damage;
            _age = 0f;
            _launched = true;
        }

        private void Update()
        {
            if (!_launched) return;

            float dt = Time.deltaTime;
            _age += dt;
            if (_age >= maxLifetime)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 nextVel = _velocity + new Vector3(0f, gravity * dt, 0f);
            Vector3 avgVel = 0.5f * (_velocity + nextVel);
            Vector3 step = avgVel * dt;
            float dist = step.magnitude;

            if (dist > 0.0001f)
            {
                Vector3 dir = step / dist;
                RaycastHit[] hits = Physics.SphereCastAll(transform.position, hitRadius, dir, dist, ~0, QueryTriggerInteraction.Ignore);
                float bestDist = float.MaxValue;
                RaycastHit bestHit = default;
                bool found = false;

                for (int i = 0; i < hits.Length; i++)
                {
                    Collider c = hits[i].collider;
                    if (c == null) continue;
                    if (_owner != null && (c.gameObject == _owner || c.transform.IsChildOf(_owner.transform))) continue;
                    if (hits[i].distance < bestDist)
                    {
                        bestDist = hits[i].distance;
                        bestHit = hits[i];
                        found = true;
                    }
                }

                if (found)
                {
                    HandleImpact(bestHit);
                    return;
                }
            }

            transform.position += step;
            transform.Rotate(new Vector3(420f, 310f, 180f) * dt, Space.Self);
            _velocity = nextVel;
        }

        private void HandleImpact(RaycastHit hit)
        {
            HealthComponent hp = hit.collider.GetComponent<HealthComponent>();
            if (hp == null) hp = hit.collider.GetComponentInParent<HealthComponent>();
            if (hp != null && !hp.IsDead)
            {
                hp.TakeDamage(_damage, _owner, DamageType.Stone, hit.point, _velocity.normalized);
                SurvivalHUD.Instance?.FlashHitmarker(hp.IsDead);
            }
            Destroy(gameObject);
        }
    }
}
