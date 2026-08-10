using UnityEngine;
using System.Collections.Generic;

[RequireComponent(typeof(Bounty))]
[RequireComponent(typeof(Rigidbody))]
public abstract class BountyMovement : MonoBehaviour
{
    private static readonly RaycastHit[] SharedWallProbeHits = new RaycastHit[128];
    private static PhysicMaterial frictionlessMovementMaterial;

    [Header("Wall avoidance")]
    [SerializeField, Min(0.1f)] private float wallProbeDistance = 2f;
    [SerializeField, Range(0.05f, 1f)] private float wallProbeRadiusScale = 0.45f;

    protected Bounty bounty;
    protected Rigidbody body;
    protected Vector3 moveDirection;
    protected float desiredPlanarSpeed;
    private IncreCarMapDefinition arenaDefinition;
    private Collider movementCollider;
    private readonly List<Collider> ignoredWallColliders = new();

    public Vector3 CurrentDirection => moveDirection;
    public int WallReflectionCount { get; private set; }
    public int WallProbeAvoidanceCount { get; private set; }

    protected virtual RigidbodyConstraints AliveConstraints =>
        RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;

    protected virtual void Awake()
    {
        bounty = GetComponent<Bounty>();
        body = GetComponent<Rigidbody>();
        movementCollider = GetComponent<Collider>();
        ApplyFrictionlessMovementMaterial();
    }

    public void SetArena(IncreCarMapDefinition definition)
    {
        arenaDefinition = definition;
        ConfigureWallCollisionFiltering();
    }

    protected virtual void OnEnable()
    {
        if (bounty == null)
            bounty = GetComponent<Bounty>();

        if (body == null)
            body = GetComponent<Rigidbody>();

        ApplyFrictionlessMovementMaterial();

        ResetMovement();
        desiredPlanarSpeed = 0f;
        WallReflectionCount = 0;
        WallProbeAvoidanceCount = 0;
    }

    protected virtual void FixedUpdate()
    {
        if (bounty == null || bounty.IsDestroyed)
            return;

        body.isKinematic = false;
        body.useGravity = false;
        body.constraints = AliveConstraints;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        TickMovement(Time.fixedDeltaTime);
        AvoidWallAhead();
        EnforceArenaBounds();
    }

    protected virtual void OnCollisionEnter(Collision collision)
    {
        if (bounty == null || bounty.IsDestroyed || !collision.collider.CompareTag("Wall"))
            return;

        if (collision.contactCount == 0)
            return;

        Vector3 normal = GetInwardNormal(collision.GetContact(0).normal);

        if (normal.sqrMagnitude < 0.0001f)
            return;

        Vector3 incomingDirection = moveDirection.sqrMagnitude > 0.0001f
            ? moveDirection.normalized
            : FlattenDirection(body.velocity);

        if (incomingDirection.sqrMagnitude < 0.0001f || Vector3.Dot(incomingDirection, normal) >= 0f)
            return;

        float planarSpeed = Mathf.Max(
            desiredPlanarSpeed,
            new Vector3(body.velocity.x, 0f, body.velocity.z).magnitude
        );
        moveDirection = GetReflectedDirection(incomingDirection, normal);
        body.position += normal * 0.08f;
        body.velocity = moveDirection * planarSpeed;
        WallReflectionCount++;
        OnReflected();
    }

    protected virtual void OnCollisionStay(Collision collision)
    {
        if (bounty == null || bounty.IsDestroyed || !collision.collider.CompareTag("Wall"))
            return;

        Vector3 inwardNormal = GetInwardNormal(
            collision.contactCount > 0 ? collision.GetContact(0).normal : Vector3.zero
        );

        if (inwardNormal.sqrMagnitude < 0.0001f)
            return;

        if (moveDirection.sqrMagnitude > 0.0001f && Vector3.Dot(moveDirection, inwardNormal) < 0f)
            moveDirection = GetReflectedDirection(moveDirection, inwardNormal);

        body.position += inwardNormal * 0.08f;
        body.velocity = moveDirection * desiredPlanarSpeed;
    }

    protected void SetPlanarVelocity(Vector3 velocity)
    {
        velocity.y = 0f;
        desiredPlanarSpeed = velocity.magnitude;
        body.velocity = velocity;
    }

    protected static Vector3 RandomPlanarDirection()
    {
        Vector2 random = Random.insideUnitCircle;

        if (random.sqrMagnitude < 0.0001f)
            random = Vector2.right;

        random.Normalize();
        return new Vector3(random.x, 0f, random.y);
    }

    protected static Vector3 FlattenDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
    }

    protected virtual void OnReflected() { }
    protected abstract void ResetMovement();
    protected abstract void TickMovement(float deltaTime);

    private void AvoidWallAhead()
    {
        if (body == null || moveDirection.sqrMagnitude < 0.0001f)
            return;

        if (movementCollider == null)
            movementCollider = GetComponent<Collider>();

        Vector3 direction = FlattenDirection(moveDirection);
        float planarSpeed = Mathf.Max(
            desiredPlanarSpeed,
            new Vector3(body.velocity.x, 0f, body.velocity.z).magnitude
        );

        if (direction.sqrMagnitude < 0.0001f || planarSpeed <= 0.0001f)
            return;

        float planarExtent = movementCollider != null
            ? Mathf.Max(0.1f, Mathf.Max(movementCollider.bounds.extents.x, movementCollider.bounds.extents.z))
            : 0.5f;
        float probeRadius = Mathf.Max(0.08f, planarExtent * wallProbeRadiusScale);
        float probeDistance = planarExtent + Mathf.Max(wallProbeDistance, planarSpeed * Time.fixedDeltaTime * 2f);
        Vector3 origin = body.position + Vector3.up * 0.05f;
        Vector3 inwardNormal;

        if (!TryGetPredictedBoundaryNormal(direction, probeDistance, planarExtent, out inwardNormal))
        {
            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                probeRadius,
                direction,
                SharedWallProbeHits,
                probeDistance,
                Physics.AllLayers,
                QueryTriggerInteraction.Ignore
            );
            float closestDistance = float.PositiveInfinity;
            Vector3 closestNormal = Vector3.zero;

            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = SharedWallProbeHits[i].collider;

                if (hitCollider == null || !hitCollider.CompareTag("Wall") || SharedWallProbeHits[i].distance >= closestDistance)
                    continue;

                closestDistance = SharedWallProbeHits[i].distance;
                closestNormal = SharedWallProbeHits[i].normal;
            }

            if (closestNormal.sqrMagnitude < 0.0001f)
                return;

            inwardNormal = GetInwardNormal(closestNormal);
        }

        if (inwardNormal.sqrMagnitude < 0.0001f || Vector3.Dot(direction, inwardNormal) >= 0f)
            return;

        moveDirection = GetReflectedDirection(direction, inwardNormal);
        body.velocity = moveDirection * planarSpeed;
        body.position += inwardNormal * 0.03f;
        WallProbeAvoidanceCount++;
        OnReflected();
    }

    private bool TryGetPredictedBoundaryNormal(
        Vector3 direction,
        float lookAheadDistance,
        float planarExtent,
        out Vector3 inwardNormal)
    {
        inwardNormal = Vector3.zero;

        if (arenaDefinition == null)
            return false;

        Vector3 predictedPosition = body.position + direction * lookAheadDistance;

        if (arenaDefinition.Shape == IncreCarMapShape.Circle)
        {
            float limit = Mathf.Max(
                0.5f,
                arenaDefinition.CircleRadius - arenaDefinition.WallThickness * 0.5f - planarExtent - 0.1f
            );
            Vector2 predictedPlanar = new(predictedPosition.x, predictedPosition.z);

            if (predictedPlanar.magnitude < limit)
                return false;

            Vector2 radial = predictedPlanar.sqrMagnitude > 0.0001f ? predictedPlanar.normalized : Vector2.up;
            inwardNormal = new Vector3(-radial.x, 0f, -radial.y);
            return true;
        }

        Vector2 halfSize = arenaDefinition.SquareSize * 0.5f;
        float xLimit = Mathf.Max(0.5f, halfSize.x - arenaDefinition.WallThickness * 0.5f - planarExtent - 0.1f);
        float zLimit = Mathf.Max(0.5f, halfSize.y - arenaDefinition.WallThickness * 0.5f - planarExtent - 0.1f);

        if (predictedPosition.x > xLimit)
            inwardNormal += Vector3.left;
        else if (predictedPosition.x < -xLimit)
            inwardNormal += Vector3.right;

        if (predictedPosition.z > zLimit)
            inwardNormal += Vector3.back;
        else if (predictedPosition.z < -zLimit)
            inwardNormal += Vector3.forward;

        if (inwardNormal.sqrMagnitude < 0.0001f)
            return false;

        inwardNormal.Normalize();
        return true;
    }

    private void EnforceArenaBounds()
    {
        if (movementCollider == null)
            movementCollider = GetComponent<Collider>();

        if (!ConstrainToArena(body, movementCollider, ref moveDirection))
            return;

        WallReflectionCount++;
        OnReflected();
    }

    public bool ConstrainToArena(Rigidbody targetBody, Collider targetCollider, ref Vector3 direction)
    {
        if (arenaDefinition == null || targetBody == null)
            return false;

        Bounds bounds = targetCollider != null ? targetCollider.bounds : new Bounds(targetBody.position, Vector3.one);
        float planarExtent = Mathf.Max(0.1f, Mathf.Max(bounds.extents.x, bounds.extents.z));
        Vector3 position = targetBody.position;
        Vector3 reflectedNormal = Vector3.zero;

        if (arenaDefinition.Shape == IncreCarMapShape.Circle)
        {
            float limit = Mathf.Max(
                0.5f,
                arenaDefinition.CircleRadius - arenaDefinition.WallThickness * 0.5f - planarExtent
            );
            Vector2 planarPosition = new(position.x, position.z);

            if (planarPosition.magnitude <= limit + 0.05f)
                return false;

            Vector2 radial = planarPosition.sqrMagnitude > 0.0001f ? planarPosition.normalized : Vector2.up;
            float releasedRadius = Mathf.Max(0.5f, limit - 0.2f);
            position.x = radial.x * releasedRadius;
            position.z = radial.y * releasedRadius;
            reflectedNormal = new Vector3(-radial.x, 0f, -radial.y);
        }
        else
        {
            Vector2 halfSize = arenaDefinition.SquareSize * 0.5f;
            float xLimit = Mathf.Max(0.5f, halfSize.x - arenaDefinition.WallThickness * 0.5f - planarExtent);
            float zLimit = Mathf.Max(0.5f, halfSize.y - arenaDefinition.WallThickness * 0.5f - planarExtent);

            if (position.x > xLimit + 0.05f)
            {
                position.x = Mathf.Max(0.5f, xLimit - 0.2f);
                reflectedNormal += Vector3.left;
            }
            else if (position.x < -xLimit - 0.05f)
            {
                position.x = -Mathf.Max(0.5f, xLimit - 0.2f);
                reflectedNormal += Vector3.right;
            }

            if (position.z > zLimit + 0.05f)
            {
                position.z = Mathf.Max(0.5f, zLimit - 0.2f);
                reflectedNormal += Vector3.back;
            }
            else if (position.z < -zLimit - 0.05f)
            {
                position.z = -Mathf.Max(0.5f, zLimit - 0.2f);
                reflectedNormal += Vector3.forward;
            }

            if (reflectedNormal.sqrMagnitude < 0.0001f)
                return false;

            reflectedNormal.Normalize();
        }

        Vector3 incoming = direction.sqrMagnitude > 0.0001f
            ? direction.normalized
            : FlattenDirection(targetBody.velocity);
        float planarSpeed = new Vector3(targetBody.velocity.x, 0f, targetBody.velocity.z).magnitude;

        if (targetBody == body)
            planarSpeed = Mathf.Max(planarSpeed, desiredPlanarSpeed);

        if (incoming.sqrMagnitude > 0.0001f && Vector3.Dot(incoming, reflectedNormal) < 0f)
            direction = FlattenDirection(Vector3.Reflect(incoming, reflectedNormal));

        targetBody.position = position;
        targetBody.velocity = direction * planarSpeed;
        return true;
    }

    private Vector3 GetInwardNormal(Vector3 surfaceNormal)
    {
        surfaceNormal.y = 0f;

        if (surfaceNormal.sqrMagnitude < 0.0001f)
            return Vector3.zero;

        surfaceNormal.Normalize();
        Vector3 toCenter = new Vector3(-body.position.x, 0f, -body.position.z);

        if (toCenter.sqrMagnitude > 0.0001f && Vector3.Dot(surfaceNormal, toCenter) < 0f)
            surfaceNormal = -surfaceNormal;

        return surfaceNormal;
    }

    private Vector3 GetReflectedDirection(Vector3 incomingDirection, Vector3 inwardNormal)
    {
        Vector3 reflected = FlattenDirection(Vector3.Reflect(incomingDirection, inwardNormal));

        if (arenaDefinition != null && arenaDefinition.Shape == IncreCarMapShape.Circle)
        {
            Vector3 toCenter = FlattenDirection(new Vector3(-body.position.x, 0f, -body.position.z));

            if (toCenter.sqrMagnitude > 0.0001f)
                reflected = toCenter;
        }

        if (Vector3.Dot(reflected, inwardNormal) <= 0.02f)
            reflected = FlattenDirection(Vector3.Lerp(reflected, inwardNormal, 0.2f));

        return reflected;
    }

    private void ConfigureWallCollisionFiltering()
    {
        if (this is Bounty_Stop)
            return;

        if (movementCollider == null)
            movementCollider = GetComponent<Collider>();

        if (movementCollider == null)
            return;

        foreach (Collider wallCollider in ignoredWallColliders)
            if (wallCollider != null)
                Physics.IgnoreCollision(movementCollider, wallCollider, false);

        ignoredWallColliders.Clear();

        foreach (GameObject wall in GameObject.FindGameObjectsWithTag("Wall"))
        {
            Collider wallCollider = wall != null ? wall.GetComponent<Collider>() : null;

            if (wallCollider == null)
                continue;

            Physics.IgnoreCollision(movementCollider, wallCollider, true);
            ignoredWallColliders.Add(wallCollider);
        }

        foreach (Collider floorCollider in FindObjectsOfType<Collider>())
        {
            if (floorCollider == null || !floorCollider.gameObject.activeInHierarchy || floorCollider.gameObject.name != "Floor")
                continue;

            Physics.IgnoreCollision(movementCollider, floorCollider, true);
            ignoredWallColliders.Add(floorCollider);
        }
    }

    private void ApplyFrictionlessMovementMaterial()
    {
        if (movementCollider == null)
            movementCollider = GetComponent<Collider>();

        if (movementCollider == null)
            return;

        if (frictionlessMovementMaterial == null)
        {
            frictionlessMovementMaterial = new PhysicMaterial("IncreCar Bounty Frictionless")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                bounciness = 0f,
                frictionCombine = PhysicMaterialCombine.Minimum,
                bounceCombine = PhysicMaterialCombine.Minimum
            };
        }

        movementCollider.sharedMaterial = frictionlessMovementMaterial;
    }
}
