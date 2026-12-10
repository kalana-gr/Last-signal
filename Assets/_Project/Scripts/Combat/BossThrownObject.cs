using LastSignal.Audio;
using LastSignal.Player;
using UnityEngine;

namespace LastSignal.Combat
{
    /// <summary>
    /// Swept SphereCast debris projectile thrown by Subject Zero in the Nuclear Lab.
    /// Blocked cleanly by Reactor Hall pillars, walls, and floors.
    /// </summary>
    public class BossThrownObject : MonoBehaviour
    {
        [SerializeField] private float gravity = -14.0f;
        [SerializeField] private float hitRadius = 0.26f;
        [SerializeField] private float maxLifetime = 4.0f;

        private Vector3 _velocity;
        private GameObject _owner;
        private float _damage = 24f;
        private float _age;
        private bool _launched;
        private Material _fxMat;

        public void Launch(Vector3 initialVelocity, GameObject owner, float damage = 24f)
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
            Vector3 step = 0.5f * (_velocity + nextVel) * dt;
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
                    HandleImpact(bestHit, dir);
                    return;
                }
            }

            transform.position += step;
            transform.Rotate(new Vector3(260f, 340f, 190f) * dt, Space.Self);
            _velocity = nextVel;
        }

        private void HandleImpact(RaycastHit hit, Vector3 travelDir)
        {
            Collider c = hit.collider;
            bool hitPlayer = c.CompareTag("Player") || c.GetComponentInParent<PlayerSurvivalSystem>() != null;
            if (hitPlayer)
            {
                PlayerSurvivalSystem surv = c.GetComponentInParent<PlayerSurvivalSystem>();
                ChrisThirdPersonController ctrl = c.GetComponentInParent<ChrisThirdPersonController>();
                surv?.TakeDamage(_damage, triggerHitAnim: true);

                Vector3 flatDir = new Vector3(travelDir.x, 0f, travelDir.z);
                flatDir = flatDir.sqrMagnitude > 0.001f ? flatDir.normalized : Vector3.forward;
                ctrl?.ApplyKnockback(flatDir * 5.0f + Vector3.up * 1.5f);

                if (Camera.main != null)
                {
                    Camera.main.GetComponent<ThirdPersonCameraRig>()?.TriggerScreenShake(0.35f, 0.30f);
                }
            }

            AudioManager.Instance?.PlaySfx3D(SfxId.DebrisImpact, hit.point, 0.90f, 3f, 42f, 0.93f, 1.07f);
            SpawnImpactBurst(hit.point, hitPlayer ? new Color(1.0f, 0.38f, 0.16f) : new Color(0.75f, 0.72f, 0.68f));
            Destroy(gameObject);
        }

        private void SpawnImpactBurst(Vector3 pos, Color col)
        {
            GameObject fx = new GameObject("DebrisImpactFX");
            fx.transform.position = pos;
            ParticleSystem ps = fx.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.30f;
            main.loop = false;
            main.startLifetime = 0.28f;
            main.startSpeed = 4.2f;
            main.startSize = 0.16f;
            main.startColor = col;
            main.gravityModifier = 0.65f;

            var em = ps.emission;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.18f;

            ParticleSystemRenderer r = fx.GetComponent<ParticleSystemRenderer>();
            if (r != null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    _fxMat = new Material(sh);
                    _fxMat.color = col;
                    r.sharedMaterial = _fxMat;
                }
            }

            Destroy(fx, 0.75f);
        }
    }
}
