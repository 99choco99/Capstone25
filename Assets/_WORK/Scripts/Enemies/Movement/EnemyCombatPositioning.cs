using UnityEngine;
using UnityEngine.AI;

/// <summary>한 걸음의 목적지를 유지하며, 횡이동은 도착 후 잠시 대치한 뒤 이어갑니다.</summary>
public sealed class EnemyCombatPositioning
{
    private readonly NavMeshAgent agent;
    private readonly Transform body;
    private readonly EnemyData data;
    private readonly NavMeshPath path = new();
    private bool planned;
    private bool sideways;
    private int strafeDirection;
    private Vector3 targetAtPlan;
    private float requestedDistance;
    private float nextRepathTime;
    private float deadline;

    public EnemyCombatPositioning(NavMeshAgent agent, Transform body, EnemyData data)
    {
        this.agent = agent;
        this.body = body;
        this.data = data;
    }

    public void Reset()
    {
        planned = false;
        strafeDirection = 0;
        nextRepathTime = 0f;
    }

    public void Move(Vector3 target, float distance, bool moveAroundTarget)
    {
        CombatSettings settings = CombatSettings.Current;
        if (planned && (sideways != moveAroundTarget || Mathf.Abs(distance - requestedDistance) > settings.EnemyDistanceTolerance))
            Reset();

        float threshold = Mathf.Max(settings.EnemySpacingTolerance, agent.radius * 2f);
        bool targetMoved = Flat(target - targetAtPlan).sqrMagnitude > threshold * threshold;

        if (!planned)
        {
            if (Time.time < nextRepathTime || (!moveAroundTarget && Flat(body.position - target).magnitude >= distance - settings.EnemySpacingTolerance))
            {
                Hold();
                return;
            }
            Plan(target, distance, moveAroundTarget);
            return;
        }

        bool arrived = !agent.pathPending && agent.hasPath && agent.remainingDistance <= agent.stoppingDistance + 0.02f;
        if (Time.time >= deadline || (!agent.pathPending && (!agent.hasPath || arrived)))
        {
            CompleteStep(!arrived);
            return;
        }

        if (Time.time >= nextRepathTime && targetMoved)
            Plan(target, distance, moveAroundTarget);
    }

    private void Plan(Vector3 target, float distance, bool moveAroundTarget)
    {
        sideways = moveAroundTarget;
        requestedDistance = distance;
        targetAtPlan = target;

        Vector3 offset = Flat(body.position - target);
        if (!moveAroundTarget && offset.magnitude >= distance)
        {
            planned = false;
            Hold();
            return;
        }

        Vector3 radial = offset.sqrMagnitude > 0.0001f ? offset.normalized : -body.forward;
        float arrivalTolerance = Mathf.Max(0.02f, CombatSettings.Current.EnemyArrivalTolerance);
        float radius = moveAroundTarget ? Mathf.Max(distance, offset.magnitude) : distance + arrivalTolerance;
        agent.stoppingDistance = arrivalTolerance;
        agent.speed = moveAroundTarget ? data.strafeSpeed : data.spacingSpeed;

        float stepLength = Mathf.Max(agent.radius * 2f, data.strafeStepDistance);
        float arcAngle = Mathf.Min(data.strafeArcAngle, 2f * Mathf.Asin(Mathf.Clamp01(stepLength / Mathf.Max(0.01f, 2f * radius))) * Mathf.Rad2Deg);
        int direction = moveAroundTarget && strafeDirection != 0 ? strafeDirection : Random.value < 0.5f ? -1 : 1;
        float angle = moveAroundTarget ? arcAngle * direction : 0f;

        bool found = TryDestination(target, radial, radius, angle);
        if (!found)
        {
            angle = moveAroundTarget ? -angle : 35f * direction;
            found = TryDestination(target, radial, radius, angle);
        }
        if (!found && !moveAroundTarget)
        {
            angle = -angle;
            found = TryDestination(target, radial, radius, angle);
        }

        nextRepathTime = Time.time + Mathf.Max(0.05f, found ? data.strafeRefreshTime : data.strafeRetryTime);
        planned = found;
        if (!found)
        {
            Hold();
            return;
        }

        if (moveAroundTarget)
            strafeDirection = angle < 0f ? -1 : 1;
        float travel = Flat(agent.destination - body.position).magnitude / Mathf.Max(0.1f, agent.speed);
        deadline = Time.time + Mathf.Max(data.maxStrafeTime, travel + data.approachRetryDelay);
    }

    private bool TryDestination(Vector3 target, Vector3 radial, float radius, float angle)
    {
        Vector3 destination = target + Quaternion.AngleAxis(angle, Vector3.up) * radial * radius;
        destination.y = body.position.y;
        NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        if (!NavMesh.SamplePosition(destination, out NavMeshHit hit, data.strafeSampleDistance, filter)
            || Mathf.Abs(hit.position.y - body.position.y) > agent.height * 0.5f
            || agent.Raycast(hit.position, out _)
            || !agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
            return false;

        float radialFloor = Mathf.Min(Flat(body.position - target).magnitude, radius - CombatSettings.Current.EnemySpacingTolerance);
        if (Flat(hit.position - target).magnitude + 0.02f < radialFloor)
            return false;

        agent.isStopped = false;
        return agent.SetPath(path);
    }

    private void CompleteStep(bool blocked)
    {
        planned = false;
        float pause = sideways
            ? (blocked ? Mathf.Max(data.strafePauseTime, data.strafeRetryTime) : data.strafePauseTime)
            : data.strafeRetryTime;
        nextRepathTime = Time.time + Mathf.Max(0.05f, pause);
        Hold();
    }

    private void Hold()
    {
        if (!agent.isStopped)
            agent.isStopped = true;
    }

    private static Vector3 Flat(Vector3 value)
    {
        value.y = 0f;
        return value;
    }
}
