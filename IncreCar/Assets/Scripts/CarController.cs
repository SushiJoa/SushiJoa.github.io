using Devkit.Shared;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CarController : MonoBehaviour {

    // Settings
    public float MoveSpeed = 50;
    public float MaxSpeed = 15;
    public float Drag = 0.98f;
    public float SteerAngle = 20;
    public float Traction = 1;
    public bool AutoMode = true;
    public float pushPower = 1f;

    [Header("Bounce")]
    public string WallTag = "Wall";
    public float BouncePower = 1f;
    public bool RotateToBounceDirection = true;

    // Variables
    private Vector3 MoveForce;

    // Update is called once per frame
    private void Start()
    {
        TestSharedScript.Log();
    }

    public void ResetForMap(Vector3 position, Quaternion rotation)
    {
        MoveForce = Vector3.zero;
        transform.SetPositionAndRotation(position, rotation);
    }

    void Update() {

        float verticalInput = AutoMode ? 1f : Input.GetAxis("Vertical");

        // Moving
        MoveForce += transform.forward * MoveSpeed * verticalInput * Time.deltaTime;
        transform.position += MoveForce * Time.deltaTime;

        // Steering
        float steerInput = Input.GetAxis("Horizontal");
        transform.Rotate(Vector3.up * steerInput * MoveForce.magnitude * SteerAngle * Time.deltaTime);

        // Drag and max speed limit
        float frameIndependentDrag = Mathf.Pow(Mathf.Clamp01(Drag), Time.deltaTime * 60f);
        MoveForce *= frameIndependentDrag;
        MoveForce = Vector3.ClampMagnitude(MoveForce, MaxSpeed);

        // Traction
        Debug.DrawRay(transform.position, MoveForce.normalized * 3);
        Debug.DrawRay(transform.position, transform.forward * 3, Color.blue);
        MoveForce = Vector3.Lerp(MoveForce.normalized, transform.forward, Traction * Time.deltaTime) * MoveForce.magnitude;

        // Reposition
        if (transform.position.y != 0)
        {
            transform.position = new Vector3(transform.position.x, 0, transform.position.z);
            Debug.Log("dadsa");
        }
    }
    private void OnCollisionEnter(Collision collision)
    {
        if (collision.collider.CompareTag(WallTag))
        {
            if (MoveForce.sqrMagnitude < 0.0001f)
                return;

            ContactPoint contact = collision.GetContact(0);

            // 벽의 법선 방향
            Vector3 normal = contact.normal;

            // 탑다운/자동차 게임이면 위아래 방향 반사는 제거하는 게 보통 안전함
            normal.y = 0f;
            normal.Normalize();

            // 이미 벽에서 멀어지는 중이면 다시 반사하지 않음
            if (Vector3.Dot(MoveForce, normal) > 0f)
                return;

            float speed = MoveForce.magnitude;

            // 입사각 = 반사각
            Vector3 reflectedDirection = Vector3.Reflect(MoveForce.normalized, normal);

            IncreCarCircularWallSurface circularSurface = collision.collider.GetComponent<IncreCarCircularWallSurface>();

            if (circularSurface != null)
                reflectedDirection = circularSurface.AdjustReflectedDirection(reflectedDirection, transform.position);

            // y축 속도 제거
            reflectedDirection.y = 0f;
            reflectedDirection.Normalize();

            // 속력은 유지하고 방향만 반사
            MoveForce = reflectedDirection * speed * BouncePower;

            // 벽 안에 살짝 박혀서 덜덜거리는 것 방지
            transform.position += normal * 0.05f;

            // 차의 앞방향도 튕겨나가는 방향으로 돌림
            if (RotateToBounceDirection && reflectedDirection.sqrMagnitude > 0.0001f)
            {
                transform.forward = reflectedDirection;
            }
        }
        else if (collision.collider.CompareTag("Box"))
        {
            collision.rigidbody.AddForce((transform.forward + Vector3.up * 1.4f).normalized * pushPower, ForceMode.Impulse);
        }

    }

    // Used only by the separate MVP collision adapter. Driving remains untouched.
    public void ReflectFromSurface(Vector3 surfaceNormal)
    {
        if (MoveForce.sqrMagnitude < 0.0001f)
            return;

        surfaceNormal.y = 0f;

        if (surfaceNormal.sqrMagnitude < 0.0001f)
            return;

        surfaceNormal.Normalize();

        if (Vector3.Dot(MoveForce, surfaceNormal) > 0f)
            return;

        float speed = MoveForce.magnitude;
        Vector3 reflectedDirection = Vector3.Reflect(MoveForce.normalized, surfaceNormal);
        reflectedDirection.y = 0f;
        reflectedDirection.Normalize();
        MoveForce = reflectedDirection * speed * BouncePower;
        transform.position += surfaceNormal * 0.05f;

        if (RotateToBounceDirection && reflectedDirection.sqrMagnitude > 0.0001f)
            transform.forward = reflectedDirection;
    }

    public Vector3 MovementDirection => MoveForce.sqrMagnitude > 0.0001f
        ? MoveForce.normalized
        : transform.forward;
    public float CurrentSpeed => MoveForce.magnitude;
}
