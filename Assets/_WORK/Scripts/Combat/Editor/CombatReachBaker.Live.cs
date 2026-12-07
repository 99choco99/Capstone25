using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public static partial class CombatReachBaker
{
    // 한 번의 실제 헛스윙을 기록한 뒤, 서 있는 플레이어의 CC에 상대적인 시작 간격만 바꿔 재검사한다.
    // 반환값 한 칸은 0.0125m. 여러 번 기록한 결과는 교집합을 취하고 0.025m 안쪽 눈금에 맞춘다.
    public sealed class LiveSwing : IDisposable
    {
        public const int TicksPerMetre = 80;
        private readonly Enemy enemy;
        private readonly CharacterController body;
        private readonly EnemyAttackData attack;
        private readonly Vector3 origin, playerStart, forward;
        private readonly float bodyGap;
        private readonly List<(int frame, string point, Vector3 start, Vector3 end, float radius, float forwardDistance)> paths = new();
        private readonly PhysicsScene physics;
        private readonly Collider[] overlaps = new Collider[32];
        private readonly RaycastHit[] casts = new RaycastHit[32];
        private bool interrupted;
        private string lastPoint;
        private readonly PlayerStats stats;
        private readonly float initialHp;
        public float StartGap { get; }
        public string FirstDamagePoint { get; private set; }
        public DefenseType Defense { get; private set; }
        public float HealthLost { get; private set; }

        public LiveSwing(Enemy enemy, CharacterController body, EnemyAttackData attack)
        {
            this.enemy = enemy;
            this.body = body;
            this.attack = attack;
            origin = enemy.transform.position;
            playerStart = body.transform.position;
            Vector3 separation = Vector3.ProjectOnPlane(playerStart - origin, Vector3.up);
            StartGap = separation.magnitude;
            forward = separation.normalized;
            if (forward == Vector3.zero || Vector3.Dot(enemy.transform.forward, forward) < 0.99f)
                throw new InvalidOperationException("평지에서 적이 정지한 플레이어를 정면으로 보게 하세요.");
            bodyGap = enemy.GetComponent<NavMeshAgent>().radius + body.radius;
            physics = body.gameObject.scene.GetPhysicsScene();
            stats = body.GetComponent<PlayerStats>();
            initialHp = stats.CurrentHp;
            Weapon.EditorHitSweep += Record;
            stats.OnDamage += OnDamage;
        }

        private void OnDamage(DamageResult result)
        {
            interrupted = true;
            if (result.Request.Attacker == enemy.gameObject && enemy.Combat.CurrentAttack == attack && FirstDamagePoint == null)
            {
                FirstDamagePoint = lastPoint;
                Defense = result.DefenseType;
                HealthLost = initialHp - stats.CurrentHp;
            }
        }

        private void Record(Weapon weapon, Transform point, Vector3 start, Vector3 end)
        {
            if (weapon.OwnerObject != enemy.gameObject || enemy.Combat.CurrentAttack != attack) return;
            if ((body.transform.position - playerStart).sqrMagnitude > 0.0001f) interrupted = true;
            lastPoint = weapon.Slot + "/" + point.name;
            paths.Add((Time.frameCount, lastPoint, start, end, weapon.HitCheckRadius, Vector3.Dot(enemy.transform.position - origin, forward)));
        }

        public void Dispose()
        {
            Weapon.EditorHitSweep -= Record;
            if (stats != null) stats.OnDamage -= OnDamage;
        }

        public HashSet<int> Measure(ISet<string> bladePoints)
        {
            if (interrupted || paths.Count == 0)
                throw new InvalidOperationException("완전한 헛스윙이 필요합니다. 플레이어를 사거리 밖에 세우고 다시 측정하세요.");
            Physics.SyncTransforms();
            float limit = 0f;
            foreach (var p in paths)
                limit = Mathf.Max(limit, Mathf.Max(Vector3.Dot(p.start - origin, forward), Vector3.Dot(p.end - origin, forward)) + p.radius);
            limit += body.bounds.extents.magnitude + Vector3.Distance(body.bounds.center, body.transform.position);
            Vector3 toBody = Vector3.ProjectOnPlane(body.transform.position - origin, Vector3.up);
            HashSet<int> valid = new();
            for (int i = Mathf.CeilToInt(bodyGap * TicksPerMetre); i <= Mathf.CeilToInt(limit * TicksPerMetre); i++)
            {
                float gap = (float)i / TicksPerMetre;
                Vector3 shift = toBody - forward * gap;
                int firstFrame = -1;
                bool bladeOnly = true;
                foreach (var p in paths)
                {
                    if (firstFrame >= 0 && p.frame != firstFrame) break;
                    // 이보다 가까우면 몸 충돌로 전진 궤적 자체가 바뀌므로 평행 이동한 표본으로 판정하지 않는다.
                    if (gap - p.forwardDistance < bodyGap) { bladeOnly = false; break; }
                    if (!Touches(p.start + shift, p.end + shift, p.radius)) continue;
                    firstFrame = p.frame;
                    if (!bladePoints.Contains(p.point)) { bladeOnly = false; break; }
                }
                if (bladeOnly && firstFrame >= 0) valid.Add(i);
            }
            return valid;
        }

        private bool Touches(Vector3 start, Vector3 end, float radius)
        {
            Vector3 delta = end - start;
            float distance = delta.magnitude;
            int mask = 1 << body.gameObject.layer;
            if (distance > 0.001f)
            {
                if (Overlaps(start, radius, mask)) return true;
                int n = physics.SphereCast(start, radius, delta / distance, casts, distance, mask, QueryTriggerInteraction.Ignore);
                if (n == casts.Length) throw new InvalidOperationException("측정 공간에 콜라이더가 너무 많습니다.");
                for (int i = 0; i < n; i++) if (casts[i].collider == body) return true;
            }
            return Overlaps(end, radius, mask);
        }

        private bool Overlaps(Vector3 point, float radius, int mask)
        {
            int n = physics.OverlapSphere(point, radius, overlaps, mask, QueryTriggerInteraction.Ignore);
            if (n == overlaps.Length) throw new InvalidOperationException("측정 공간에 콜라이더가 너무 많습니다.");
            for (int i = 0; i < n; i++) if (overlaps[i] == body) return true;
            return false;
        }

        public static bool TryGetBand(HashSet<int> ticks, out float min, out float max)
        {
            min = max = 0f;
            int bestWidth = -1;
            foreach (int tick in ticks)
            {
                if (ticks.Contains(tick - 1)) continue;
                int last = tick;
                while (ticks.Contains(last + 1)) last++;
                int lo = tick + tick % 2, hi = last - last % 2;
                if (hi <= lo || hi - lo < bestWidth || (hi - lo == bestWidth && lo <= min * TicksPerMetre)) continue;
                bestWidth = hi - lo;
                min = (float)lo / TicksPerMetre;
                max = (float)hi / TicksPerMetre;
            }
            return bestWidth >= 0;
        }
    }
}
