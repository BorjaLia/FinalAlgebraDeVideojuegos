using CustomMath;
using System.Collections.Generic;
using UnityEngine;

namespace BSP
{
    public class BSPManager : MonoBehaviour
    {
        [Header("Camera Settings")]
        [SerializeField] public Camera sceneCamera;
        [SerializeField] public float raysPerDegreeX = 0.1f;
        [SerializeField] public float raysPerDegreeY = 0.1f;

        [Header("Recursion Settings")]
        [SerializeField] public bool limitRecursionByDistance = false;
        [SerializeField] public int maxRecursionDepth = 15;
        [SerializeField] public float minSegmentDistance = 0.01f;

        [Header("Visual")]
        [SerializeField] public GameObject planeObject;
        [SerializeField] public Transform environmentParent;

        private BSPBuilder builder;
        private BSPVisualizer visualizer;
        private BSPNode bspRoot;
        private Frustum frustum = new Frustum();

        public HashSet<BSPRoom> visibleRooms = new HashSet<BSPRoom>();
        private int lastVisibleRoomsCount = -1;

        private void Start()
        {
            visualizer = new BSPVisualizer(planeObject, environmentParent);
            builder = new BSPBuilder(visualizer);

            builder.BuildDummyLevel();
            bspRoot = builder.RootNode;
        }

        private void Update()
        {
            if (sceneCamera == null || bspRoot == null) return;

            frustum.Update(sceneCamera);
            visibleRooms.Clear();

            BSPRoom currentRoom = bspRoot.GetRoom(new Vec3(sceneCamera.transform.position));
            if (currentRoom != null)
            {
                visibleRooms.Add(currentRoom);
            }

            ProcessFrustumRayGrid();
            visualizer.DrawPortalOutlines(builder.AllPortals);

            ApplyFrustumCulling();

            if (visibleRooms.Count != lastVisibleRoomsCount)
            {
                Debug.Log($"Visible Rooms: {visibleRooms.Count}");
                lastVisibleRoomsCount = visibleRooms.Count;
            }
        }

        private void ApplyFrustumCulling()
        {
            // Set all to invisible
            foreach (GameObject obj in visualizer.allCachedObjects)
            {
                if (obj != null) obj.SetActive(false);
            }

            // Set visible if:
            foreach (BSPRoom room in visibleRooms)
            {
                // we are a visible room
                foreach (GameObject obj in room.cachedObjects)
                {
                    if (obj == null) continue;

                    if (frustum.IsInside(new Vec3(obj.transform.position), 0.5f))
                    {
                        // we are inside the frustum
                        obj.SetActive(true);
                    }
                }
            }
        }

        private void ProcessFrustumRayGrid()
        {
            float fovY = sceneCamera.fieldOfView;
            float fovX = fovY * sceneCamera.aspect;

            // Get how many rays we need  according to the parameters
            int raysX = Mathf.CeilToInt(fovX * raysPerDegreeX);
            int raysY = Mathf.CeilToInt(fovY * raysPerDegreeY);

            // Near plane size
            float halfHeight = Mathf.Tan(fovY * 0.5f * Mathf.Deg2Rad) * sceneCamera.nearClipPlane;
            float halfWidth = halfHeight * sceneCamera.aspect;

            Vec3 camPos = new Vec3(sceneCamera.transform.position);
            Vec3 forward = new Vec3(sceneCamera.transform.forward);
            Vec3 right = new Vec3(sceneCamera.transform.right);
            Vec3 up = new Vec3(sceneCamera.transform.up);

            for (int x = 0; x <= raysX; x++)
            {
                for (int y = 0; y <= raysY; y++)
                {
                    // Normalize from -1 to 1
                    float u = (raysX == 0) ? 0 : ((float)x / raysX) * 2f - 1f;
                    float v = (raysY == 0) ? 0 : ((float)y / raysY) * 2f - 1f;

                    //Calculate the point on the near plane to get the direction
                    Vec3 pointOnNearPlane = new Vec3(sceneCamera.transform.position +
                                               (forward * sceneCamera.nearClipPlane) +
                                               (right * (u * halfWidth)) +
                                               (up * (v * halfHeight)));

                    Vec3 rayDir = new Vec3(pointOnNearPlane - sceneCamera.transform.position).normalized;

                    CastRayAndFindRooms(camPos, rayDir);
                }
            }
        }

        private void CastRayAndFindRooms(Vec3 origin, Vec3 direction)
        {
            MyPlane farPlane = frustum.planes[1];

            // We exit if parallel to the far plane
            float denom = Vec3.Dot(farPlane.normal, direction);
            if (Mathf.Abs(denom) < 0.0001f) return;

            // the magnitude of the ray (unti)
            float tFar = -(Vec3.Dot(farPlane.normal, origin) + farPlane.distance) / denom;
            // the 3d point on the plane that our ray goes to
            Vec3 endPoint = origin + (direction * tFar);

            Vec3 blockPoint = endPoint;
            bool hitPortal = false;

            // Start the binary search
            bool reachedEnd = limitRecursionByDistance
                ? FindRoomsInSegmentByDistance(origin, endPoint, ref blockPoint, ref hitPortal)
                : FindRoomsInSegment(origin, endPoint, ref blockPoint, ref hitPortal);

            // Debug ray
            Color rayColor = reachedEnd ? Color.green : (hitPortal ? Color.blue : Color.red);
            Debug.DrawLine(origin, blockPoint, rayColor);
        }

        private bool FindRoomsInSegmentByDistance(Vec3 start, Vec3 end, ref Vec3 outBlockPoint, ref bool hitPortal)
        {
            // If both the start and end are in the same room, early exit
            BSPRoom startRoom = bspRoot.GetRoom(start);
            BSPRoom endRoom = bspRoot.GetRoom(end);

            if (startRoom == endRoom)
            {
                if (startRoom != null) visibleRooms.Add(startRoom);
                return true;
            }

            // If the ray is very short, we check if we hit a portal or a wall
            if (Vec3.Distance(start, end) < minSegmentDistance)
            {
                return CheckWallOrPortal(start, startRoom, ref outBlockPoint, ref hitPortal);
            }

            // Find the room in the mid point
            Vec3 midPoint = Vec3.Lerp(start, end, 0.5f);
            bool canContinue = FindRoomsInSegmentByDistance(start, midPoint, ref outBlockPoint, ref hitPortal);

            // If start to midPoint is true (they connect) we check the following half
            if (canContinue)
            {
                return FindRoomsInSegmentByDistance(midPoint, end, ref outBlockPoint, ref hitPortal);
            }

            return false;
        }

        private bool FindRoomsInSegment(Vec3 start, Vec3 end, ref Vec3 outBlockPoint, ref bool hitPortal, int currentDepth = 0)
        {
            // If both the start and end are in the same room, early exit
            BSPRoom startRoom = bspRoot.GetRoom(start);
            BSPRoom endRoom = bspRoot.GetRoom(end);

            if (startRoom == endRoom)
            {
                if (startRoom != null) visibleRooms.Add(startRoom);
                return true;
            }

            // If we reached the max recursion depth, we check if we hit a portal or a wall
            if (currentDepth >= maxRecursionDepth)
            {
                return CheckWallOrPortal(start, startRoom, ref outBlockPoint, ref hitPortal);
            }

            // Find the room in the mid point
            Vec3 midPoint = Vec3.Lerp(start, end, 0.5f);
            bool canContinue = FindRoomsInSegment(start, midPoint, ref outBlockPoint, ref hitPortal, currentDepth + 1);

            // If start to midPoint is true (they connect) we check the following half
            if (canContinue)
            {
                return FindRoomsInSegment(midPoint, end, ref outBlockPoint, ref hitPortal, currentDepth + 1);
            }

            return false;
        }

        private bool CheckWallOrPortal(Vec3 point, BSPRoom startRoom, ref Vec3 outBlockPoint, ref bool hitPortal)
        {
            if (startRoom != null) visibleRooms.Add(startRoom);
            bool passedPortal = false;

            if (startRoom != null)
            {
                // we check if we're hitting a wall
                foreach (Wall w in startRoom.walls)
                {
                    float distToPlane = Mathf.Abs(Vec3.Dot(w.plane.normal, point) + w.plane.distance);
                    // if we are hitting a wall, we check if we're hitting a portal
                    if (distToPlane < 0.05f)
                    {
                        foreach (Portal p in w.portals)
                        {
                            // same projection we do on the portal Start.
                            float localStartX = Vec3.Dot(point, p.rightVec);
                            float localStartY = Vec3.Dot(point, p.upPlaneVec);

                            // If the ray hits inside the bounds of the portal, we check passedPortal
                            if (localStartX >= p.minX - 0.05f && localStartX <= p.maxX + 0.05f &&
                                localStartY >= p.minY - 0.05f && localStartY <= p.maxY + 0.05f)
                            {
                                passedPortal = true;
                                hitPortal = true;

                                if (p.nextRoom != null) visibleRooms.Add(p.nextRoom);

                                break;
                            }
                        }
                    }
                    // If we did hit a portal, we stop checking
                    if (passedPortal) break;
                }
            }

            if (!passedPortal) outBlockPoint = point;
            return passedPortal;
        }
    }
}