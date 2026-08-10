using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class IncreCarMapManager : MonoBehaviour
{
    private readonly List<IncreCarMapDefinition> definitions = new();
    private readonly List<GameObject> disabledLegacyObjects = new();
    private readonly List<Material> runtimeMaterials = new();

    private GameObject activeMapRoot;

    public IReadOnlyList<IncreCarMapDefinition> Definitions => definitions;
    public IncreCarMapDefinition CurrentMap { get; private set; }

    public event Action<IncreCarMapDefinition> OnMapActivated;

    public void Configure(IEnumerable<IncreCarMapDefinition> mapDefinitions)
    {
        definitions.Clear();

        if (mapDefinitions != null)
            definitions.AddRange(mapDefinitions);

        definitions.RemoveAll(definition => definition == null || string.IsNullOrWhiteSpace(definition.Id));
        definitions.Sort((left, right) => left.SortOrder.CompareTo(right.SortOrder));
        DisableLegacyArena();
    }

    public bool ActivateMap(IncreCarMapDefinition definition)
    {
        if (definition == null || !definitions.Contains(definition))
            return false;

        DestroyActiveMap();
        CurrentMap = definition;
        activeMapRoot = definition.MapPrefab != null
            ? Instantiate(definition.MapPrefab)
            : BuildRuntimeMap(definition);
        activeMapRoot.name = $"Active Map - {definition.DisplayName}";
        Physics.SyncTransforms();
        OnMapActivated?.Invoke(definition);
        return true;
    }

    private GameObject BuildRuntimeMap(IncreCarMapDefinition definition)
    {
        GameObject root = new($"Runtime {definition.DisplayName}");
        Material floorMaterial = CreateMaterial($"{definition.Id} Floor", definition.FloorColor);
        Material wallMaterial = CreateMaterial($"{definition.Id} Wall", definition.WallColor);

        if (definition.Shape == IncreCarMapShape.Circle)
            BuildCircle(root.transform, definition, floorMaterial, wallMaterial);
        else
            BuildSquare(root.transform, definition, floorMaterial, wallMaterial);

        return root;
    }

    private static void BuildSquare(
        Transform root,
        IncreCarMapDefinition definition,
        Material floorMaterial,
        Material wallMaterial)
    {
        Vector2 size = definition.SquareSize;
        float thickness = definition.WallThickness;
        CreatePrimitive(
            PrimitiveType.Cube,
            "Floor",
            root,
            new Vector3(0f, -0.5f, 0f),
            new Vector3(size.x, 1f, size.y),
            Quaternion.identity,
            floorMaterial,
            false
        );

        CreateWall(root, "North Wall", new Vector3(0f, 0f, size.y * 0.5f), new Vector3(size.x + thickness * 2f, 1.5f, thickness), Quaternion.identity, wallMaterial);
        CreateWall(root, "South Wall", new Vector3(0f, 0f, -size.y * 0.5f), new Vector3(size.x + thickness * 2f, 1.5f, thickness), Quaternion.identity, wallMaterial);
        CreateWall(root, "East Wall", new Vector3(size.x * 0.5f, 0f, 0f), new Vector3(thickness, 1.5f, size.y), Quaternion.identity, wallMaterial);
        CreateWall(root, "West Wall", new Vector3(-size.x * 0.5f, 0f, 0f), new Vector3(thickness, 1.5f, size.y), Quaternion.identity, wallMaterial);
    }

    private static void BuildCircle(
        Transform root,
        IncreCarMapDefinition definition,
        Material floorMaterial,
        Material wallMaterial)
    {
        float radius = definition.CircleRadius;
        GameObject floor = CreatePrimitive(
            PrimitiveType.Cylinder,
            "Floor",
            root,
            new Vector3(0f, -0.5f, 0f),
            new Vector3(radius * 2f, 0.5f, radius * 2f),
            Quaternion.identity,
            floorMaterial,
            false
        );
        floor.GetComponent<Collider>().enabled = true;

        int segments = definition.CircleWallSegments;
        float segmentLength = 2f * Mathf.PI * radius / segments * 1.08f;

        for (int i = 0; i < segments; i++)
        {
            float angle = i * 360f / segments;
            Vector3 radial = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            GameObject wall = CreateWall(
                root,
                $"Circle Wall {i + 1:00}",
                radial * radius,
                new Vector3(segmentLength, 1.5f, definition.WallThickness),
                Quaternion.Euler(0f, angle, 0f),
                wallMaterial
            );
            IncreCarCircularWallSurface surface = wall.AddComponent<IncreCarCircularWallSurface>();
            surface.Configure(root.position, definition.CircularCenterReflectionBias);
        }
    }

    private static GameObject CreateWall(
        Transform root,
        string name,
        Vector3 position,
        Vector3 scale,
        Quaternion rotation,
        Material material)
    {
        GameObject wall = CreatePrimitive(PrimitiveType.Cube, name, root, position, scale, rotation, material, true);
        wall.tag = "Wall";
        Rigidbody wallBody = wall.AddComponent<Rigidbody>();
        wallBody.useGravity = false;
        wallBody.constraints = RigidbodyConstraints.FreezeAll;
        wallBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        return wall;
    }

    private static GameObject CreatePrimitive(
        PrimitiveType primitiveType,
        string name,
        Transform parent,
        Vector3 position,
        Vector3 scale,
        Quaternion rotation,
        Material material,
        bool isWall)
    {
        GameObject instance = GameObject.CreatePrimitive(primitiveType);
        instance.name = name;
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = position;
        instance.transform.localRotation = rotation;
        instance.transform.localScale = scale;
        Renderer targetRenderer = instance.GetComponent<Renderer>();

        if (targetRenderer != null && material != null)
            targetRenderer.sharedMaterial = material;

        if (!isWall)
            instance.layer = 0;

        return instance;
    }

    private Material CreateMaterial(string materialName, Color color)
    {
        Shader shader = Shader.Find("Standard");
        Material material = new(shader != null ? shader : Shader.Find("Diffuse"))
        {
            name = materialName,
            color = color
        };
        runtimeMaterials.Add(material);
        return material;
    }

    private void DisableLegacyArena()
    {
        foreach (GameObject wall in GameObject.FindGameObjectsWithTag("Wall"))
        {
            if (wall == null || wall.transform.IsChildOf(transform))
                continue;

            wall.SetActive(false);
            disabledLegacyObjects.Add(wall);
        }

        GameObject legacyFloor = GameObject.Find("Floor");

        if (legacyFloor != null && legacyFloor.activeSelf)
        {
            legacyFloor.SetActive(false);
            disabledLegacyObjects.Add(legacyFloor);
        }
    }

    private void DestroyActiveMap()
    {
        if (activeMapRoot != null)
        {
            activeMapRoot.SetActive(false);
            Destroy(activeMapRoot);
            activeMapRoot = null;
        }

        foreach (Material material in runtimeMaterials)
            if (material != null)
                Destroy(material);

        runtimeMaterials.Clear();
    }

    private void OnDestroy()
    {
        DestroyActiveMap();

        foreach (GameObject legacyObject in disabledLegacyObjects)
            if (legacyObject != null)
                legacyObject.SetActive(true);
    }
}
