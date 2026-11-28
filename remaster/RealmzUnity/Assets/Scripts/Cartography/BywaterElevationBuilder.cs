using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Realmz.Cartography
{
    /// <summary>
    /// Generates the stepped heightfield terrain mesh at canonical coordinates
    /// (x + 0.5, elev, -(y + 0.5)), welding contiguous equal-elevation plateaus,
    /// emitting vertical cliff faces (cliff_rock via TEXCOORD1.x), baking crease AO
    /// (TEXCOORD1.y), attaching a MeshCollider, and building ShallowWaterPlane.
    /// </summary>
    public sealed class BywaterElevationBuilder : MonoBehaviour
    {
        public const int SubdivisionsPerTile = 2;

        [Header("Materials")]
        public Material terrainMaterial;
        public Material waterMaterial;

        [Header("Generated References")]
        public MeshFilter terrainMeshFilter;
        public MeshRenderer terrainMeshRenderer;
        public MeshCollider terrainMeshCollider;
        public GameObject waterPlaneObject;
        public GameObject outerApronObject;

        public int LastCliffTriangleCount { get; private set; }
        public Mesh LastBuiltMesh { get; private set; }

        private Mesh _ownedTerrainMesh;
        private Mesh _ownedWaterMesh;
        private Mesh _ownedApronMesh;
        private GameObject _combatPatchObject;
        private Mesh _ownedCombatPatchMesh;
        private CartographyWorldData _lastWorldData;

        private void OnDestroy()
        {
            ClearCombatArenaPatch();

            if (_ownedTerrainMesh != null)
            {
                if (terrainMeshFilter != null && terrainMeshFilter.sharedMesh == _ownedTerrainMesh)
                {
                    terrainMeshFilter.sharedMesh = null;
                }
                if (terrainMeshCollider != null && terrainMeshCollider.sharedMesh == _ownedTerrainMesh)
                {
                    terrainMeshCollider.sharedMesh = null;
                }
                DestroySafe(_ownedTerrainMesh);
                _ownedTerrainMesh = null;
            }

            if (_ownedWaterMesh != null)
            {
                if (waterPlaneObject != null)
                {
                    MeshFilter wf = waterPlaneObject.GetComponent<MeshFilter>();
                    if (wf != null && wf.sharedMesh == _ownedWaterMesh)
                    {
                        wf.sharedMesh = null;
                    }
                }
                DestroySafe(_ownedWaterMesh);
                _ownedWaterMesh = null;
            }

            if (_ownedApronMesh != null)
            {
                if (outerApronObject != null)
                {
                    MeshFilter af = outerApronObject.GetComponent<MeshFilter>();
                    if (af != null && af.sharedMesh == _ownedApronMesh)
                    {
                        af.sharedMesh = null;
                    }
                }
                DestroySafe(_ownedApronMesh);
                _ownedApronMesh = null;
            }
        }

        public void Rebuild(CartographyWorldData data)
        {
            if (data == null)
            {
                data = CartographyWorldData.BuildBywaterProofLayout();
            }

            _lastWorldData = data;

            if (terrainMeshFilter == null)
            {
                terrainMeshFilter = GetComponent<MeshFilter>();
                if (terrainMeshFilter == null) terrainMeshFilter = gameObject.AddComponent<MeshFilter>();
            }
            if (terrainMeshRenderer == null)
            {
                terrainMeshRenderer = GetComponent<MeshRenderer>();
                if (terrainMeshRenderer == null) terrainMeshRenderer = gameObject.AddComponent<MeshRenderer>();
            }
            if (terrainMeshCollider == null)
            {
                terrainMeshCollider = GetComponent<MeshCollider>();
                if (terrainMeshCollider == null) terrainMeshCollider = gameObject.AddComponent<MeshCollider>();
            }

            if (_ownedTerrainMesh != null)
            {
                if (terrainMeshFilter.sharedMesh == _ownedTerrainMesh) terrainMeshFilter.sharedMesh = null;
                if (terrainMeshCollider.sharedMesh == _ownedTerrainMesh) terrainMeshCollider.sharedMesh = null;
                DestroySafe(_ownedTerrainMesh);
                _ownedTerrainMesh = null;
            }

            Mesh builtMesh = BuildTerrainMesh(data, out int cliffTris);
            _ownedTerrainMesh = builtMesh;
            LastCliffTriangleCount = cliffTris;
            LastBuiltMesh = builtMesh;

            terrainMeshFilter.sharedMesh = builtMesh;
            terrainMeshCollider.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;
            terrainMeshCollider.sharedMesh = builtMesh;
            terrainMeshRenderer.shadowCastingMode = ShadowCastingMode.On;
            terrainMeshRenderer.receiveShadows = true;

            if (terrainMaterial != null)
            {
                terrainMeshRenderer.sharedMaterial = terrainMaterial;
            }

            EnsureWaterPlane(data);
            EnsureOuterDioramaApron(data);
            ClearCombatArenaPatch();
        }

        public void ApplyCombatArenaPatch(CartographyWorldData data, int minTileX, int maxTileX, int minTileY, int maxTileY)
        {
            if (data == null)
            {
                data = _lastWorldData ?? CartographyWorldData.BuildBywaterProofLayout();
            }

            if (_lastWorldData == null || LastBuiltMesh == null)
            {
                Rebuild(data);
                return;
            }

            _lastWorldData = data;

            int clampedMinX = Mathf.Clamp(Mathf.Min(minTileX, maxTileX) - 1, 0, data.Width - 1);
            int clampedMaxX = Mathf.Clamp(Mathf.Max(minTileX, maxTileX) + 1, 0, data.Width - 1);
            int clampedMinY = Mathf.Clamp(Mathf.Min(minTileY, maxTileY) - 1, 0, data.Height - 1);
            int clampedMaxY = Mathf.Clamp(Mathf.Max(minTileY, maxTileY) + 1, 0, data.Height - 1);

            Transform existing = transform.Find("CombatArenaTerrainPatch");
            if (existing != null)
            {
                _combatPatchObject = existing.gameObject;
            }
            else if (_combatPatchObject == null)
            {
                _combatPatchObject = new GameObject("CombatArenaTerrainPatch");
                _combatPatchObject.transform.SetParent(transform, false);
            }

            _combatPatchObject.transform.localPosition = Vector3.zero;
            _combatPatchObject.transform.localRotation = Quaternion.identity;
            _combatPatchObject.transform.localScale = Vector3.one;

            MeshFilter mf = _combatPatchObject.GetComponent<MeshFilter>();
            if (mf == null) mf = _combatPatchObject.AddComponent<MeshFilter>();
            MeshRenderer mr = _combatPatchObject.GetComponent<MeshRenderer>();
            if (mr == null) mr = _combatPatchObject.AddComponent<MeshRenderer>();
            MeshCollider mc = _combatPatchObject.GetComponent<MeshCollider>();
            if (mc == null) mc = _combatPatchObject.AddComponent<MeshCollider>();

            if (_ownedCombatPatchMesh != null)
            {
                if (mf.sharedMesh == _ownedCombatPatchMesh) mf.sharedMesh = null;
                if (mc.sharedMesh == _ownedCombatPatchMesh) mc.sharedMesh = null;
                DestroySafe(_ownedCombatPatchMesh);
                _ownedCombatPatchMesh = null;
            }

            Mesh patchMesh = BuildTerrainMeshRegion(data, clampedMinX, clampedMaxX, clampedMinY, clampedMaxY, 0.004f, out _);
            _ownedCombatPatchMesh = patchMesh;

            mf.sharedMesh = patchMesh;
            mc.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;
            mc.sharedMesh = patchMesh;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;

            Material sharedTerrainMat = terrainMaterial != null
                ? terrainMaterial
                : (terrainMeshRenderer != null ? terrainMeshRenderer.sharedMaterial : null);
            if (sharedTerrainMat != null)
            {
                mr.sharedMaterial = sharedTerrainMat;
            }
        }

        public void ClearCombatArenaPatch()
        {
            if (_combatPatchObject == null)
            {
                Transform existing = transform.Find("CombatArenaTerrainPatch");
                if (existing != null)
                {
                    _combatPatchObject = existing.gameObject;
                }
            }

            if (_ownedCombatPatchMesh != null)
            {
                if (_combatPatchObject != null)
                {
                    MeshFilter mf = _combatPatchObject.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh == _ownedCombatPatchMesh)
                    {
                        mf.sharedMesh = null;
                    }
                    MeshCollider mc = _combatPatchObject.GetComponent<MeshCollider>();
                    if (mc != null && mc.sharedMesh == _ownedCombatPatchMesh)
                    {
                        mc.sharedMesh = null;
                    }
                }
                DestroySafe(_ownedCombatPatchMesh);
                _ownedCombatPatchMesh = null;
            }

            if (_combatPatchObject != null)
            {
                DestroySafe(_combatPatchObject);
                _combatPatchObject = null;
            }
        }

        public void EnsureWaterPlane()
        {
            EnsureWaterPlane(_lastWorldData);
        }

        public void EnsureWaterPlane(CartographyWorldData data)
        {
            if (data == null)
            {
                data = CartographyWorldData.BuildBywaterProofLayout();
            }

            Transform existing = transform.Find("ShallowWaterPlane");
            if (existing != null)
            {
                waterPlaneObject = existing.gameObject;
            }
            else if (waterPlaneObject == null)
            {
                waterPlaneObject = new GameObject("ShallowWaterPlane");
                waterPlaneObject.transform.SetParent(transform, false);
            }

            waterPlaneObject.transform.localPosition = new Vector3(
                data.Width * 0.5f,
                data.WaterSurfaceHeight,
                -data.Height * 0.5f);
            waterPlaneObject.transform.localRotation = Quaternion.identity;
            waterPlaneObject.transform.localScale = Vector3.one;

            MeshFilter wf = waterPlaneObject.GetComponent<MeshFilter>();
            if (wf == null) wf = waterPlaneObject.AddComponent<MeshFilter>();
            MeshRenderer wr = waterPlaneObject.GetComponent<MeshRenderer>();
            if (wr == null) wr = waterPlaneObject.AddComponent<MeshRenderer>();

            if (_ownedWaterMesh != null)
            {
                if (wf.sharedMesh == _ownedWaterMesh) wf.sharedMesh = null;
                DestroySafe(_ownedWaterMesh);
                _ownedWaterMesh = null;
            }

            _ownedWaterMesh = BuildWaterPlaneMesh(data.Width, data.Height);
            wf.sharedMesh = _ownedWaterMesh;

            wr.shadowCastingMode = ShadowCastingMode.Off;
            wr.receiveShadows = true;
            if (waterMaterial != null)
            {
                wr.sharedMaterial = waterMaterial;
            }
        }

        private static void DestroySafe(Object obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(obj);
            }
            else
            {
                DestroyImmediate(obj);
            }
        }

        public static Mesh BuildTerrainMesh(CartographyWorldData data, out int cliffTriangleCount)
        {
            if (data == null)
            {
                data = CartographyWorldData.BuildBywaterProofLayout();
            }

            return BuildTerrainMeshRegion(data, 0, data.Width - 1, 0, data.Height - 1, 0f, out cliffTriangleCount);
        }

        internal static Mesh BuildTerrainMeshRegion(
            CartographyWorldData data,
            int startTx,
            int endTx,
            int startTy,
            int endTy,
            float yOffset,
            out int cliffTriangleCount)
        {
            if (data == null)
            {
                data = CartographyWorldData.BuildBywaterProofLayout();
            }

            int w = data.Width;
            int h = data.Height;
            int minTx = Mathf.Clamp(startTx, 0, w - 1);
            int maxTx = Mathf.Clamp(endTx, minTx, w - 1);
            int minTy = Mathf.Clamp(startTy, 0, h - 1);
            int maxTy = Mathf.Clamp(endTy, minTy, h - 1);
            int regionW = maxTx - minTx + 1;
            int regionH = maxTy - minTy + 1;

            const int sub = SubdivisionsPerTile;
            const float step = 1.0f / sub;
            const float chamferDrop = 0.06f;

            int estimatedQuads = regionW * regionH * sub * sub;
            List<Vector3> verts = new List<Vector3>(estimatedQuads + regionW * regionH * 4);
            List<Vector3> norms = new List<Vector3>(estimatedQuads + regionW * regionH * 4);
            List<Vector4> tangs = new List<Vector4>(estimatedQuads + regionW * regionH * 4);
            List<Color> colors = new List<Color>(estimatedQuads + regionW * regionH * 4);
            List<Vector2> uv0 = new List<Vector2>(estimatedQuads + regionW * regionH * 4);
            List<Vector2> uv1 = new List<Vector2>(estimatedQuads + regionW * regionH * 4);
            List<Vector2> uv2 = new List<Vector2>(estimatedQuads + regionW * regionH * 4);
            List<int> tris = new List<int>(estimatedQuads * 6 + regionW * regionH * 12);

            // Cache welded plateau vertices by (subgridX, subgridZ, quantizedElevation)
            Dictionary<long, int> plateauVertCache = new Dictionary<long, int>(estimatedQuads);

            // 1. Horizontal plateau surface quads (welded across contiguous equal-elevation tiles)
            for (int ty = minTy; ty <= maxTy; ty++)
            {
                for (int tx = minTx; tx <= maxTx; tx++)
                {
                    CartographyTile tile = data.GetTile(tx, ty);
                    float yElev = tile.Elevation;
                    int elevKey = Mathf.RoundToInt(yElev * 1000f);

                    for (int sy = 0; sy < sub; sy++)
                    {
                        for (int sx = 0; sx < sub; sx++)
                        {
                            int gx0 = tx * sub + sx;
                            int gx1 = gx0 + 1;
                            int gzNorth = ty * sub + sy;
                            int gzSouth = gzNorth + 1;

                            int i00 = GetOrAddPlateauVertex(data, w, h, gx0, gzSouth, step, yElev, elevKey, chamferDrop, yOffset,
                                plateauVertCache, verts, norms, tangs, colors, uv0, uv1, uv2);
                            int i10 = GetOrAddPlateauVertex(data, w, h, gx1, gzSouth, step, yElev, elevKey, chamferDrop, yOffset,
                                plateauVertCache, verts, norms, tangs, colors, uv0, uv1, uv2);
                            int i11 = GetOrAddPlateauVertex(data, w, h, gx1, gzNorth, step, yElev, elevKey, chamferDrop, yOffset,
                                plateauVertCache, verts, norms, tangs, colors, uv0, uv1, uv2);
                            int i01 = GetOrAddPlateauVertex(data, w, h, gx0, gzNorth, step, yElev, elevKey, chamferDrop, yOffset,
                                plateauVertCache, verts, norms, tangs, colors, uv0, uv1, uv2);

                            // Winding for +Y up normal in Unity LH coords: (0, 2, 1) and (0, 3, 2)
                            tris.Add(i00);
                            tris.Add(i11);
                            tris.Add(i10);
                            tris.Add(i00);
                            tris.Add(i01);
                            tris.Add(i11);
                        }
                    }
                }
            }

            // 2. Stepped vertical cliff walls (and outer diorama skirt rim)
            int cliffTriStart = tris.Count;
            float topRimOffset = chamferDrop * 0.5f;

            for (int ty = minTy; ty <= maxTy; ty++)
            {
                float zNorth = -ty;
                float zSouth = -(ty + 1);

                for (int tx = minTx; tx <= maxTx; tx++)
                {
                    CartographyTile hereTile = data.GetTile(tx, ty);
                    float eHere = hereTile.Elevation;
                    float biomeHint = EncodeBiomeHint(hereTile.BiomeZone);
                    float topY = eHere - topRimOffset;

                    // South face (neighbor at ty + 1, Z = -(ty + 1), outward Vector3.back)
                    CheckAndEmitCliff(data, tx, ty + 1, eHere, biomeHint, topY, topRimOffset, yOffset,
                        new Vector3(tx + 1, topY, zSouth), new Vector3(tx, topY, zSouth),
                        Vector3.back, verts, norms, tangs, colors, uv0, uv1, uv2, tris);

                    // North face (neighbor at ty - 1, Z = -ty, outward Vector3.forward)
                    CheckAndEmitCliff(data, tx, ty - 1, eHere, biomeHint, topY, topRimOffset, yOffset,
                        new Vector3(tx, topY, zNorth), new Vector3(tx + 1, topY, zNorth),
                        Vector3.forward, verts, norms, tangs, colors, uv0, uv1, uv2, tris);

                    // West face (neighbor at tx - 1, X = tx, outward Vector3.left)
                    CheckAndEmitCliff(data, tx - 1, ty, eHere, biomeHint, topY, topRimOffset, yOffset,
                        new Vector3(tx, topY, zSouth), new Vector3(tx, topY, zNorth),
                        Vector3.left, verts, norms, tangs, colors, uv0, uv1, uv2, tris);

                    // East face (neighbor at tx + 1, X = tx + 1, outward Vector3.right)
                    CheckAndEmitCliff(data, tx + 1, ty, eHere, biomeHint, topY, topRimOffset, yOffset,
                        new Vector3(tx + 1, topY, zNorth), new Vector3(tx + 1, topY, zSouth),
                        Vector3.right, verts, norms, tangs, colors, uv0, uv1, uv2, tris);
                }
            }

            cliffTriangleCount = (tris.Count - cliffTriStart) / 3;

            bool isFullMap = minTx == 0 && maxTx == w - 1 && minTy == 0 && maxTy == h - 1;
            string meshName = isFullMap
                ? $"Cartography_Terrain_{w}x{h}"
                : $"Cartography_TerrainPatch_{minTx}_{maxTx}x{minTy}_{maxTy}";

            Mesh mesh = new Mesh
            {
                name = meshName,
                indexFormat = verts.Count > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTangents(tangs);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, uv1);
            mesh.SetUVs(2, uv2);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static int GetOrAddPlateauVertex(
            CartographyWorldData data,
            int w,
            int h,
            int gx,
            int gz,
            float step,
            float yElev,
            int elevKey,
            float chamferDrop,
            float yOffset,
            Dictionary<long, int> cache,
            List<Vector3> verts,
            List<Vector3> norms,
            List<Vector4> tangs,
            List<Color> colors,
            List<Vector2> uv0,
            List<Vector2> uv1,
            List<Vector2> uv2)
        {
            long key = ((long)(uint)(elevKey + 32768) << 32) | ((long)(uint)gz << 16) | (uint)gx;
            if (cache.TryGetValue(key, out int existingIdx))
            {
                return existingIdx;
            }

            float wx = gx * step;
            float worldY = gz * step;
            float wz = -worldY;

            SampleCornerWeights(data, wx, worldY, yElev, out Color splat, out float ao, out float biomeHint);
            float rimDrop = ComputeCornerRimDrop(data, wx, worldY, yElev, chamferDrop);

            int idx = verts.Count;
            verts.Add(new Vector3(wx, yElev - rimDrop + yOffset, wz));
            norms.Add(Vector3.up);
            tangs.Add(new Vector4(1f, 0f, 0f, -1f));
            colors.Add(splat);
            uv0.Add(new Vector2(wx / w, 1f - worldY / h));
            uv1.Add(new Vector2(0f, ao));
            uv2.Add(new Vector2(biomeHint, yElev));

            cache[key] = idx;
            return idx;
        }

        private static void CheckAndEmitCliff(
            CartographyWorldData data,
            int nx,
            int ny,
            float eHere,
            float biomeHint,
            float topY,
            float topRimOffset,
            float yOffset,
            Vector3 topLeft,
            Vector3 topRight,
            Vector3 outwardDir,
            List<Vector3> verts,
            List<Vector3> norms,
            List<Vector4> tangs,
            List<Color> colors,
            List<Vector2> uv0,
            List<Vector2> uv1,
            List<Vector2> uv2,
            List<int> tris)
        {
            float eNeighbor;
            float botY;
            if (data.InBounds(nx, ny))
            {
                eNeighbor = data.GetTile(nx, ny).Elevation;
                // Tuck cliff base down by rim offset so it seats cleanly against chamfered lower rims
                botY = eNeighbor - topRimOffset;
            }
            else
            {
                eNeighbor = -0.75f;
                botY = eNeighbor;
            }

            int hereKey = Mathf.RoundToInt(eHere * 1000f);
            int neighborKey = Mathf.RoundToInt(eNeighbor * 1000f);
            if (hereKey <= neighborKey)
            {
                return;
            }

            float leftDrop = ComputeCornerRimDrop(data, topLeft.x, -topLeft.z, eHere, topRimOffset * 2f);
            float rightDrop = ComputeCornerRimDrop(data, topRight.x, -topRight.z, eHere, topRimOffset * 2f);
            Vector3 adjTopLeft = new Vector3(topLeft.x, eHere - leftDrop + yOffset, topLeft.z);
            Vector3 adjTopRight = new Vector3(topRight.x, eHere - rightDrop + yOffset, topRight.z);
            Vector3 botRight = new Vector3(adjTopRight.x, botY + yOffset, adjTopRight.z);
            Vector3 botLeft = new Vector3(adjTopLeft.x, botY + yOffset, adjTopLeft.z);

            Vector3 cliffNormal = (outwardDir + new Vector3(0f, 0.14f, 0f)).normalized;
            Vector3 tangDir = (adjTopRight - adjTopLeft).normalized;
            Vector4 tangent = new Vector4(tangDir.x, tangDir.y, tangDir.z, 1f);

            int baseIdx = verts.Count;
            verts.Add(botLeft);
            verts.Add(botRight);
            verts.Add(adjTopRight);
            verts.Add(adjTopLeft);

            for (int k = 0; k < 4; k++)
            {
                norms.Add(cliffNormal);
                tangs.Add(tangent);
                colors.Add(new Color(0f, 0f, 0f, 0f));
                uv2.Add(new Vector2(biomeHint, eHere));
            }

            uv0.Add(new Vector2(0f, 0f));
            uv0.Add(new Vector2(1f, 0f));
            uv0.Add(new Vector2(1f, 1f));
            uv0.Add(new Vector2(0f, 1f));

            // TEXCOORD1.x = 1.0 (cliff_rock slice 5), TEXCOORD1.y = crease AO darkened at cliff base
            uv1.Add(new Vector2(1f, 0.42f));
            uv1.Add(new Vector2(1f, 0.42f));
            uv1.Add(new Vector2(1f, 0.94f));
            uv1.Add(new Vector2(1f, 0.94f));

            // Outward front-facing winding in Unity left-handed coordinates
            tris.Add(baseIdx + 0);
            tris.Add(baseIdx + 1);
            tris.Add(baseIdx + 2);
            tris.Add(baseIdx + 0);
            tris.Add(baseIdx + 2);
            tris.Add(baseIdx + 3);
        }

        private void EnsureOuterDioramaApron(CartographyWorldData data)
        {
            if (data == null)
            {
                return;
            }

            Transform existing = transform.Find("OuterDioramaApron");
            if (existing != null)
            {
                outerApronObject = existing.gameObject;
            }
            else if (outerApronObject == null)
            {
                outerApronObject = new GameObject("OuterDioramaApron");
                outerApronObject.transform.SetParent(transform, false);
            }

            outerApronObject.transform.localPosition = Vector3.zero;
            outerApronObject.transform.localRotation = Quaternion.identity;
            outerApronObject.transform.localScale = Vector3.one;

            MeshFilter mf = outerApronObject.GetComponent<MeshFilter>();
            if (mf == null)
            {
                mf = outerApronObject.AddComponent<MeshFilter>();
            }
            MeshRenderer mr = outerApronObject.GetComponent<MeshRenderer>();
            if (mr == null)
            {
                mr = outerApronObject.AddComponent<MeshRenderer>();
            }
            if (terrainMaterial != null)
            {
                mr.sharedMaterial = terrainMaterial;
            }
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;

            if (_ownedApronMesh != null)
            {
                if (mf.sharedMesh == _ownedApronMesh)
                {
                    mf.sharedMesh = null;
                }
                DestroySafe(_ownedApronMesh);
                _ownedApronMesh = null;
            }

            List<Vector3> verts = new List<Vector3>(16);
            List<Vector3> norms = new List<Vector3>(16);
            List<Vector4> tangs = new List<Vector4>(16);
            List<Color> colors = new List<Color>(16);
            List<Vector2> uv0 = new List<Vector2>(16);
            List<Vector2> uv1 = new List<Vector2>(16);
            List<Vector2> uv2 = new List<Vector2>(16);
            List<int> tris = new List<int>(24);

            EmitOuterDioramaApron(data.Width, data.Height, -0.75f, 16f, verts, norms, tangs, colors, uv0, uv1, uv2, tris);

            Mesh apronMesh = new Mesh
            {
                name = $"Cartography_OuterApron_{data.Width}x{data.Height}"
            };
            apronMesh.SetVertices(verts);
            apronMesh.SetNormals(norms);
            apronMesh.SetTangents(tangs);
            apronMesh.SetColors(colors);
            apronMesh.SetUVs(0, uv0);
            apronMesh.SetUVs(1, uv1);
            apronMesh.SetUVs(2, uv2);
            apronMesh.SetTriangles(tris, 0);
            apronMesh.RecalculateBounds();

            _ownedApronMesh = apronMesh;
            mf.sharedMesh = apronMesh;
        }

        private static void EmitOuterDioramaApron(
            int w,
            int h,
            float apronY,
            float margin,
            List<Vector3> verts,
            List<Vector3> norms,
            List<Vector4> tangs,
            List<Color> colors,
            List<Vector2> uv0,
            List<Vector2> uv1,
            List<Vector2> uv2,
            List<int> tris)
        {
            void AddApronQuad(float x0, float x1, float zSouth, float zNorth)
            {
                int baseIdx = verts.Count;
                verts.Add(new Vector3(x0, apronY, zSouth));
                verts.Add(new Vector3(x1, apronY, zSouth));
                verts.Add(new Vector3(x1, apronY, zNorth));
                verts.Add(new Vector3(x0, apronY, zNorth));

                for (int k = 0; k < 4; k++)
                {
                    norms.Add(Vector3.up);
                    tangs.Add(new Vector4(1f, 0f, 0f, 1f));
                    colors.Add(new Color(0f, 0f, 0f, 0f));
                    uv1.Add(new Vector2(1f, 0.24f));
                    uv2.Add(new Vector2(0f, apronY));
                }

                uv0.Add(new Vector2(x0 / Mathf.Max(1, w), 0f));
                uv0.Add(new Vector2(x1 / Mathf.Max(1, w), 0f));
                uv0.Add(new Vector2(x1 / Mathf.Max(1, w), 1f));
                uv0.Add(new Vector2(x0 / Mathf.Max(1, w), 1f));

                tris.Add(baseIdx + 0);
                tris.Add(baseIdx + 2);
                tris.Add(baseIdx + 1);
                tris.Add(baseIdx + 0);
                tris.Add(baseIdx + 3);
                tris.Add(baseIdx + 2);
            }

            // North, South, West, and East rings enclosing (0..w, -h..0)
            AddApronQuad(-margin, w + margin, 0f, margin);
            AddApronQuad(-margin, w + margin, -(h + margin), -h);
            AddApronQuad(-margin, 0f, -h, 0f);
            AddApronQuad(w, w + margin, -h, 0f);
        }

        private static float EncodeBiomeHint(CartographyBiomeZone zone)
        {
            switch (zone)
            {
                case CartographyBiomeZone.SunlitWildflower:
                    return 0.25f;
                case CartographyBiomeZone.RiverbankReed:
                    return 0.50f;
                case CartographyBiomeZone.ForestShade:
                    return 0.75f;
                case CartographyBiomeZone.Blocked:
                    return 1.00f;
                default:
                    return 0.00f;
            }
        }

        private static void SampleCornerWeights(
            CartographyWorldData data,
            float wx,
            float worldY,
            float tierElevation,
            out Color splatColor,
            out float creaseAO,
            out float biomeHint)
        {
            int ix = Mathf.FloorToInt(wx - 0.001f);
            int iy = Mathf.FloorToInt(worldY - 0.001f);

            float sumR = 0f;
            float sumG = 0f;
            float sumB = 0f;
            float sumA = 0f;
            float sumAO = 0f;
            float sumBiome = 0f;
            int count = 0;
            bool touchesHigherTier = false;

            for (int dy = 0; dy <= 1; dy++)
            {
                int ty = iy + dy;
                for (int dx = 0; dx <= 1; dx++)
                {
                    int tx = ix + dx;
                    if (!data.InBounds(tx, ty))
                    {
                        continue;
                    }

                    CartographyTile t = data.GetTile(tx, ty);
                    if (Mathf.Abs(t.Elevation - tierElevation) < 0.03f)
                    {
                        sumR += t.MossWeight;
                        sumG += t.DirtWeight;
                        sumB += t.CobbleWeight;
                        sumA += t.MudWeight;
                        sumAO += t.CreaseAO;
                        sumBiome += EncodeBiomeHint(t.BiomeZone);
                        count++;
                    }
                    else if (t.Elevation > tierElevation + 0.03f)
                    {
                        touchesHigherTier = true;
                    }
                }
            }

            if (count == 0)
            {
                CartographyTile fallback = data.GetTile(Mathf.FloorToInt(wx), Mathf.FloorToInt(worldY));
                splatColor = new Color(fallback.MossWeight, fallback.DirtWeight, fallback.CobbleWeight, fallback.MudWeight);
                creaseAO = fallback.CreaseAO;
                biomeHint = EncodeBiomeHint(fallback.BiomeZone);
                return;
            }

            float inv = 1.0f / count;
            splatColor = new Color(sumR * inv, sumG * inv, sumB * inv, sumA * inv);
            creaseAO = sumAO * inv;
            biomeHint = sumBiome * inv;

            if (touchesHigherTier)
            {
                creaseAO = Mathf.Min(creaseAO, 0.58f);
            }
        }

        private static float ComputeCornerRimDrop(
            CartographyWorldData data,
            float wx,
            float worldY,
            float tierElevation,
            float drop)
        {
            int minTx = Mathf.FloorToInt(wx - 0.001f);
            int maxTx = Mathf.FloorToInt(wx + 0.001f);
            int minTy = Mathf.FloorToInt(worldY - 0.001f);
            int maxTy = Mathf.FloorToInt(worldY + 0.001f);

            for (int ty = minTy; ty <= maxTy; ty++)
            {
                for (int tx = minTx; tx <= maxTx; tx++)
                {
                    if (!data.InBounds(tx, ty) || data.GetTile(tx, ty).Elevation < tierElevation - 0.03f)
                    {
                        return drop * 0.5f;
                    }
                }
            }

            return 0f;
        }

        private static Mesh BuildWaterPlaneMesh(int width, int height)
        {
            int segsX = Mathf.Max(1, Mathf.CeilToInt(width / 8f));
            int segsZ = Mathf.Max(1, Mathf.CeilToInt(height / 8f));

            int vertsX = segsX + 1;
            int vertsZ = segsZ + 1;

            List<Vector3> verts = new List<Vector3>(vertsX * vertsZ);
            List<Vector3> norms = new List<Vector3>(vertsX * vertsZ);
            List<Vector4> tangs = new List<Vector4>(vertsX * vertsZ);
            List<Vector2> uvs = new List<Vector2>(vertsX * vertsZ);
            List<int> tris = new List<int>(segsX * segsZ * 6);

            float halfW = width * 0.5f;
            float halfH = height * 0.5f;

            for (int iz = 0; iz <= segsZ; iz++)
            {
                float tz = (float)iz / segsZ;
                float z = Mathf.Lerp(-halfH, halfH, tz);
                float v = tz * (height * 0.5f);

                for (int ix = 0; ix <= segsX; ix++)
                {
                    float tx = (float)ix / segsX;
                    float x = Mathf.Lerp(-halfW, halfW, tx);
                    float u = tx * (width * 0.5f);

                    verts.Add(new Vector3(x, 0f, z));
                    norms.Add(Vector3.up);
                    tangs.Add(new Vector4(1f, 0f, 0f, -1f));
                    uvs.Add(new Vector2(u, v));
                }
            }

            for (int iz = 0; iz < segsZ; iz++)
            {
                int row0 = iz * vertsX;
                int row1 = (iz + 1) * vertsX;
                for (int ix = 0; ix < segsX; ix++)
                {
                    int v00 = row0 + ix;
                    int v10 = v00 + 1;
                    int v01 = row1 + ix;
                    int v11 = v01 + 1;

                    tris.Add(v00);
                    tris.Add(v11);
                    tris.Add(v10);
                    tris.Add(v00);
                    tris.Add(v01);
                    tris.Add(v11);
                }
            }

            Mesh mesh = new Mesh
            {
                name = $"Cartography_ShallowWaterPlane_{width}x{height}"
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTangents(tangs);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
