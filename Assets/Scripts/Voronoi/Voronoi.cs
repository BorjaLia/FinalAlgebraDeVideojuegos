using CustomMath;
using System;
using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class Target
{
    public GameObject obj;

    public int id;

    public int currentSpace;

    public Vec3 lastPos;

    public MeshRenderer meshRenderer;

    public void SetColor(Color color)
    {
        if (meshRenderer)
        {
            meshRenderer.material.color = color;
        }
        else
        {
            Debug.LogError("No MeshRenderer found!");
        }
    }
}

//[ExecuteInEditMode]
public class Voronoi : MonoBehaviour
{
    public enum Visualizer { Planes, EzySlice }

    [Header("Visuals")]

    [SerializeField] private Visualizer currentVisualizer;


    [Header("References")]

    [SerializeField] public Transform cellParent;
    [SerializeField] public Transform planeParent;


    [Header("Objectives")]

    [SerializeField] public List<GameObject> objectives;


    [Header("Bounding box")]

    [SerializeField] public bool showBoundingBox = false;
    [SerializeField] public Color boundsColor = new Color();
    [Range(0.0f, 1.0f)] public float planesAlpha = 0.5f;


    [Header("Attributes")]

    [SerializeField] public bool randomize = true;
    [SerializeField] public int seedAmount = 10;
    [SerializeField] public Vec3 maxSize = new Vec3(100, 100, 100);


    [Header("Seeds")]

    [SerializeField] public List<Vec3> seeds = new List<Vec3>();


    [Header("PlaneVisualizer")]

    [SerializeField] public GameObject seedObject;
    [SerializeField] public GameObject planeObject;
    [SerializeField] public GameObject cellHolder;


    [Header("MeshVisualizer")]

    [SerializeField] public Material meshMaterial;


    public List<Color> cellColors = new List<Color>();

    private List<Target> targets = new List<Target>();
    private MyPlane[] boundingPlanes = new MyPlane[6];
    private List<VoronoiCell> cells = new List<VoronoiCell>();

    private PlaneVisualizer planeVisualizer;
    private MeshVisualizer meshVisualizer;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        //Dealunay

        Cleanup();

        planeVisualizer = new PlaneVisualizer(this);
        meshVisualizer = new MeshVisualizer(this);

        //Get the targets and load them into the target specific list
        LoadTargets();

        if (randomize)
        {
            RandomizeSeeds();
        }

        //Create the 6 bounding planes
        CreateBoundingBox();

        //Add the bounding planes to each of the cells
        for (int i = 0; i < seeds.Count; i++)
        {
            cells.Add(new VoronoiCell(seeds[i]));
            for (int j = 0; j < 6; j++)
            {
                cells[i].AddPlane(boundingPlanes[j]);
            }
        }

        //Iterate through every seed and generate its planes

        for (int i = 0; i < cells.Count; i++)
        {
            // Build planes limited by distance
            List<Vec3> vertices = AddCellPlanes(cells[i], i);

            OptimizeCellPlanes(cells[i], vertices);
        }

        //Add a random color to each of the cells
        for (int i = 0; i < cells.Count; i++)
        {
            Color color = UnityEngine.Random.ColorHSV();
            color.a = planesAlpha;
            cellColors.Add(color);
        }

        // Call the visualizers
        Visualize();
    }

    // Update is called once per frame
    void Update()
    {
        for (int i = 0; i < targets.Count; i++)
        {
            // Only check if we moved
            if (targets[i].lastPos == targets[i].obj.transform.position) continue;

            targets[i].lastPos = new Vec3(targets[i].obj.transform.position);

            if (targets[i].currentSpace >= 0 && cells[targets[i].currentSpace].planes.Count > 0) // Only check if in a valid space
            {
                bool isStillInside = true;
                //If we did move, first check if were still in the same space
                for (int j = 0; j < cells[targets[i].currentSpace].planes.Count; j++)
                {
                    if (!cells[targets[i].currentSpace].planes[j].GetSide(targets[i].lastPos)) { isStillInside = false; break; }
                }
                if (isStillInside) continue;
            }

            //If were not in the same space, we check every space
            bool foundNewSpace = false;
            for (int j = 0; j < cells.Count; j++)
            {
                if (cells[j].planes.Count == 0) continue;

                bool inside = true;
                for (int k = 0; k < cells[j].planes.Count; k++)
                {
                    if (!cells[j].planes[k].GetSide(targets[i].lastPos)) { inside = false; break; }
                }
                if (inside)
                {
                    Debug.Log("Target changed space!");
                    targets[i].currentSpace = j;
                    targets[i].SetColor(cellColors[j]);
                    foundNewSpace = true;
                    break;
                }
            }

            // If we arent inside anything, we default to -1
            if (!foundNewSpace)
            {
                Debug.Log("Target has no space!");
                targets[i].currentSpace = -1;
                targets[i].SetColor(new Color(1.0f, 1.0f, 1.0f, 1.0f));
            }
        }
    }

    public bool IsBoundingPlane(MyPlane plane)
    {
        for (int i = 0; i < boundingPlanes.Length; i++)
        {
            if (boundingPlanes[i] == plane) return true;
        }

        return false;
    }

    List<Vec3> AddCellPlanes(VoronoiCell cell, int cellId)
    {
        const float tolerance = 0.001f;

        // Start with the 8 corners of the bounding box as the cell's current space
        List<Vec3> vertices = GetBoundingBoxCorners();

        // Gather all other seeds
        List<Vec3> otherSeeds = new List<Vec3>(cells.Count - 1);

        for (int i = 0; i < cells.Count; i++)
        {
            if (i != cellId) otherSeeds.Add(cells[i].seed);
        }

        // Sort other seeds from closest to farthest
        SelectionSort(otherSeeds, cell.seed);

        for (int i = 0; i < otherSeeds.Count; i++)
        {
            float seedDistSqr = (otherSeeds[i] - cell.seed).sqrMagnitude;
            if (seedDistSqr <= MathU.EPSILON * MathU.EPSILON) continue;

            // Max squared distance from the seed to its current space
            float maxDistSqr = 0.0f;

            for (int j = 0; j < vertices.Count; j++)
            {
                float distanceSqr = (vertices[j] - cell.seed).sqrMagnitude;
                if (distanceSqr > maxDistSqr) maxDistSqr = distanceSqr;
            }

            // If dist > 2 * maxDist (distSqr > 4 * maxDistSqr),
            // neither this seed nor any farther seed can intersect the cell
            if (seedDistSqr > 4.0f * maxDistSqr + tolerance) break;

            // Create the bisecting plane
            Vec3 difference = cell.seed - otherSeeds[i];
            MyPlane newPlane = new MyPlane(difference.normalized, (cell.seed + otherSeeds[i]) / 2.0f);

            // Discard this plane immediately if it doesn't cut any vertex
            bool cutsCell = false;
            for (int j = 0; j < vertices.Count; j++)
            {
                if (newPlane.GetDistanceToPoint(vertices[j]) < -tolerance) { cutsCell = true; break; }
            }
            if (!cutsCell) continue;

            // Remove vertices sliced off by the new plane
            for (int j = vertices.Count - 1; j >= 0; j--)
            {
                if (newPlane.GetDistanceToPoint(vertices[j]) < -tolerance) vertices.RemoveAt(j);
            }

            // Add new vertices where newPlane intersects pairs of existing planes
            for (int a = 0; a < cell.planes.Count; a++)
            {
                for (int b = a + 1; b < cell.planes.Count; b++)
                {
                    if (!MyPlane.TriPlaneIntersect(newPlane, cell.planes[a], cell.planes[b], out Vec3 point)) continue;

                    bool inside = true;
                    for (int k = 0; k < cell.planes.Count; k++)
                    {
                        if (k == a || k == b) continue;
                        if (cell.planes[k].GetDistanceToPoint(point) < -tolerance) { inside = false; break; }
                    }

                    if (inside)
                    {
                        bool exists = false;
                        for (int v = 0; v < vertices.Count; v++)
                        {
                            if ((vertices[v] - point).sqrMagnitude < tolerance * tolerance)
                            {
                                exists = true;
                                break;
                            }
                        }
                        if (!exists) vertices.Add(point);
                    }
                }
            }

            cell.AddPlane(newPlane);
        }


        return vertices;
    }

    void OptimizeCellPlanes(VoronoiCell cell, List<Vec3> vertices)
    {
        // Discard any plane that no longer forms a face (< 3 vertices on it)

        const float tolerance = 0.001f;

        for (int p = cell.planes.Count - 1; p >= 0; p--)
        {
            int onPlane = 0;
            for (int v = 0; v < vertices.Count; v++)
            {
                if (Mathf.Abs(cell.planes[p].GetDistanceToPoint(vertices[v])) < tolerance) onPlane++;
            }
            if (onPlane < 3) cell.planes.RemoveAt(p);
        }
    }

    List<Vec3> GetBoundingBoxCorners()
    {
        Vec3 h = maxSize / 2.0f;
        List<Vec3> corners = new List<Vec3>(8);

        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                    corners.Add(new Vec3(x * h.x, y * h.y, z * h.z));
        return corners;
    }

    void Cleanup()
    {
        // Backwards for loop in case we want to use DestryInmmediate
        for (int i = cellParent.childCount - 1; i >= 0; i--)
        {
            Destroy(cellParent.GetChild(i).gameObject);
        }
        for (int i = planeParent.childCount - 1; i >= 0; i--)
        {
            Destroy(planeParent.GetChild(i).gameObject);
        }
    }

    void LoadTargets()
    {
        for (int i = 0; i < objectives.Count; i++)
        {
            Target target = new Target();

            target.id = i;
            target.obj = objectives[i];
            target.currentSpace = -1;
            target.lastPos = new Vec3();
            target.meshRenderer = target.obj.GetComponent<MeshRenderer>();

            targets.Add(target);
        }
    }

    void CreateBoundingBox()
    {
        // Bounding planes

        /// bottom
        boundingPlanes[0] = new MyPlane(Vec3.up, maxSize.y / 2);

        /// top
        boundingPlanes[1] = new MyPlane(Vec3.down, maxSize.y / 2);

        /// left
        boundingPlanes[2] = new MyPlane(Vec3.right, maxSize.x / 2);

        /// right
        boundingPlanes[3] = new MyPlane(Vec3.left, maxSize.x / 2);

        /// back
        boundingPlanes[4] = new MyPlane(Vec3.forward, maxSize.z / 2);

        /// front
        boundingPlanes[5] = new MyPlane(Vec3.back, maxSize.z / 2);
    }

    void Visualize()
    {
        switch (currentVisualizer)
        {
            case Visualizer.Planes:
                planeVisualizer.Initialize(cells, boundingPlanes);
                break;
            case Visualizer.EzySlice:
                meshVisualizer.Initialize(cells);
                break;
            default:
                break;
        }
    }

    void RandomizeSeeds()
    {
        seeds.Clear();
        for (int i = 0; i < seedAmount; i++)
        {
            seeds.Add(new Vec3(UnityEngine.Random.Range(-maxSize.x / 2, maxSize.x / 2), UnityEngine.Random.Range(-maxSize.y / 2, maxSize.y / 2), UnityEngine.Random.Range(-maxSize.z / 2, maxSize.z / 2)));
        }
    }

    public static void SelectionSort(List<Vec3> positions, Vec3 relativePosition)
    {
        for (int i = 0; i < positions.Count - 1; i++)
        {
            int closestIndex = i;
            float closestDistSqr = (positions[i] - relativePosition).sqrMagnitude;

            for (int j = i + 1; j < positions.Count; j++)
            {
                float distSqr = (positions[j] - relativePosition).sqrMagnitude;
                if (distSqr < closestDistSqr)
                {
                    closestDistSqr = distSqr;
                    closestIndex = j;
                }
            }

            if (closestIndex != i)
            {
                Vec3 temp = positions[i];
                positions[i] = positions[closestIndex];
                positions[closestIndex] = temp;
            }
        }
    }
}
