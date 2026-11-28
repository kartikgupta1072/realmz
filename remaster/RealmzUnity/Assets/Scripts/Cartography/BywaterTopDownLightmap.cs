using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Realmz.Cartography
{
    /// <summary>
    /// Maintains the top-down lightmap RenderTexture (_TopDownLightmapTex + _TopDownLightmapBounds)
    /// and static baked world map (_WorldStaticMap: R=1-canopy/cliff AO, G=shoreline SDF proximity, B=lantern glow)
    /// aligned to canonical coordinates (X in [0, Width], Z in [-Height, 0]).
    /// </summary>
    [ExecuteAlways]
    public sealed class BywaterTopDownLightmap : MonoBehaviour
    {
        public const int LightmapResolution = 256;
        public const string GeneratorShaderName = "Hidden/Realmz/CartographyTopDownLightmapGen";

        private static readonly int TopDownLightmapTexId = Shader.PropertyToID("_TopDownLightmapTex");
        private static readonly int TopDownLightmapBoundsId = Shader.PropertyToID("_TopDownLightmapBounds");
        private static readonly int WorldStaticMapId = Shader.PropertyToID("_WorldStaticMap");
        private static readonly int FogOfWarTexId = Shader.PropertyToID("_FogOfWarTex");
        private static readonly int FogOfWarEnabledId = Shader.PropertyToID("_FogOfWarEnabled");

        private static readonly int SimTimeId = Shader.PropertyToID("_SimTime");
        private static readonly int WorldSizeId = Shader.PropertyToID("_WorldSize");
        private static readonly int CloudShadowColorId = Shader.PropertyToID("_CloudShadowColor");
        private static readonly int CanopyShadowColorId = Shader.PropertyToID("_CanopyShadowColor");
        private static readonly int CloudStrengthId = Shader.PropertyToID("_CloudStrength");

        [Header("Appearance")]
        public Color cloudShadowColor = new Color(0.56f, 0.62f, 0.74f, 1f);
        public Color canopyShadowColor = new Color(0.48f, 0.54f, 0.66f, 1f);
        [Range(0f, 1f)] public float cloudStrength = 0.82f;

        private RenderTexture _lightmapRT;
        private Texture2D _worldStaticMap;
        private Texture2D _fogOfWarTex;
        private Color32[] _fogPixelScratch;
        private ulong _lastFogHash;
        private bool _hasFogHash;
        private bool _fogOfWarEnabled;
        private Texture2D _fallbackTexture;
        private Material _generatorMaterial;
        private bool _configured;
        private int _worldWidth = CartographyWorldData.GridWidth;
        private int _worldHeight = CartographyWorldData.GridHeight;
        private bool _lastBlitValid;
        private float _lastBlitSimTime;
        private Color _lastBlitCloudColor;
        private Color _lastBlitCanopyColor;
        private float _lastBlitCloudStrength;
        private int _lastBlitWorldWidth;
        private int _lastBlitWorldHeight;

        public RenderTexture LightmapRT => _lightmapRT;
        public Texture2D WorldStaticMap => _worldStaticMap;
        public Texture2D FogOfWarTexture => _fogOfWarTex;
        public bool FogOfWarEnabled => _fogOfWarEnabled;
        public Vector4 WorldBounds => new Vector4(0f, -_worldHeight, 1f / _worldWidth, 1f / _worldHeight);

        private void OnEnable()
        {
            if (!_configured)
            {
                ConfigureFromWorldData(CartographyWorldData.BuildBywaterProofLayout());
            }
            UpdateLightmap(Application.isPlaying ? Time.time : 0f);
        }

        private void OnDisable()
        {
            ReleaseResources();
        }

        public void ConfigureFromWorldData(CartographyWorldData data)
        {
            if (data == null)
            {
                data = CartographyWorldData.BuildBywaterProofLayout();
            }

            _worldWidth = Mathf.Max(1, data.Width);
            _worldHeight = Mathf.Max(1, data.Height);
            int staticRes = Mathf.Clamp(Mathf.Max(_worldWidth, _worldHeight) * 8, 128, 512);

            if (_worldStaticMap == null || _worldStaticMap.width != staticRes || _worldStaticMap.height != staticRes)
            {
                if (_worldStaticMap != null)
                {
                    DestroySafe(_worldStaticMap);
                }

                _worldStaticMap = new Texture2D(staticRes, staticRes, TextureFormat.RGBA32, false, true)
                {
                    name = "Bywater_WorldStaticMap",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            // 1. Multi-source BFS from land (!IsWater) tiles for shoreline distance field
            int[,] waterBfsDist = ComputeShoreBfsDistances(data, _worldWidth, _worldHeight);

            // 2. Spatial bucket props & lanterns so 90x90 baking stays < 15ms with zero caps
            const float bucketSize = 4f;
            int bucketsX = Mathf.Max(1, Mathf.CeilToInt(_worldWidth / bucketSize));
            int bucketsY = Mathf.Max(1, Mathf.CeilToInt(_worldHeight / bucketSize));
            int bucketCount = bucketsX * bucketsY;

            var props = data.Props;
            List<int>[] canopyBuckets = new List<int>[bucketCount];
            List<int> bridgeProps = new List<int>(4);
            for (int i = 0; i < props.Count; i++)
            {
                CartographyPropPlacement prop = props[i];
                if (prop.Kind == CartographyPropKind.StoneBridge)
                {
                    bridgeProps.Add(i);
                }

                if (!prop.CastsCanopyShadow)
                {
                    continue;
                }

                float radius = Mathf.Max(0.5f, prop.CanopyRadius);
                float pyCoord = -prop.WorldPosition.z;
                InsertIntoBuckets(canopyBuckets, bucketsX, bucketsY, bucketSize, prop.WorldPosition.x, pyCoord, radius, i);
            }

            var lanterns = data.Lanterns;
            List<int>[] lanternBuckets = new List<int>[bucketCount];
            for (int j = 0; j < lanterns.Count; j++)
            {
                CartographyLanternSource l = lanterns[j];
                float radius = Mathf.Max(0.5f, l.Radius);
                float lyCoord = -l.WorldXZ.y;
                InsertIntoBuckets(lanternBuckets, bucketsX, bucketsY, bucketSize, l.WorldXZ.x, lyCoord, radius, j);
            }

            Color[] pixels = new Color[staticRes * staticRes];
            float[] rawShore = new float[staticRes * staticRes];
            bool[] waterPixelMask = new bool[staticRes * staticRes];

            for (int py = 0; py < staticRes; py++)
            {
                float v = (py + 0.5f) / staticRes;
                // Canonical shader UV: lmUV.y = (ws.z - (-Height)) / Height -> ws.z = -(1 - v) * Height
                float worldY = (1f - v) * _worldHeight;
                float wz = -worldY;
                int ty = Mathf.Clamp(Mathf.FloorToInt(worldY), 0, _worldHeight - 1);
                int by = Mathf.Clamp(Mathf.FloorToInt(worldY / bucketSize), 0, bucketsY - 1);

                for (int px = 0; px < staticRes; px++)
                {
                    float u = (px + 0.5f) / staticRes;
                    float wx = u * _worldWidth;
                    int tx = Mathf.Clamp(Mathf.FloorToInt(wx), 0, _worldWidth - 1);
                    int bx = Mathf.Clamp(Mathf.FloorToInt(wx / bucketSize), 0, bucketsX - 1);
                    int bIdx = by * bucketsX + bx;

                    CartographyTile curTile = data.GetTile(tx, ty);

                    float canDark = 0f;
                    float cliffAO = 0f;
                    float minLandDist = EvaluatePixelLightingAndShore(
                        data,
                        wx,
                        wz,
                        worldY,
                        tx,
                        ty,
                        canopyBuckets[bIdx],
                        bridgeProps,
                        lanternBuckets[bIdx],
                        checkLandDist: curTile.IsWater && waterBfsDist[tx, ty] <= 2,
                        out canDark,
                        out float lanternGlow);

                    float shoreProx = curTile.IsWater ? Mathf.Clamp01(1f - minLandDist / 0.55f) : 1f;
                    int pixIdx = py * staticRes + px;
                    rawShore[pixIdx] = shoreProx;
                    waterPixelMask[pixIdx] = curTile.IsWater;
                    pixels[pixIdx] = new Color(
                        1f - canDark,
                        shoreProx,
                        Mathf.Clamp01(lanternGlow),
                        1f);
                }
            }

            // 3x3 Gaussian smoothing pass ([1,2,1; 2,4,2; 1,2,1] / 16) on .g ONLY for water pixels
            for (int py = 0; py < staticRes; py++)
            {
                int py0 = py > 0 ? py - 1 : 0;
                int py2 = py + 1 < staticRes ? py + 1 : staticRes - 1;
                int row0 = py0 * staticRes;
                int row1 = py * staticRes;
                int row2 = py2 * staticRes;

                for (int px = 0; px < staticRes; px++)
                {
                    int pixIdx = row1 + px;
                    if (!waterPixelMask[pixIdx])
                    {
                        continue;
                    }

                    int px0 = px > 0 ? px - 1 : 0;
                    int px2 = px + 1 < staticRes ? px + 1 : staticRes - 1;

                    float smoothed =
                        (rawShore[row0 + px0] + 2f * rawShore[row0 + px] + rawShore[row0 + px2] +
                         2f * rawShore[row1 + px0] + 4f * rawShore[pixIdx] + 2f * rawShore[row1 + px2] +
                         rawShore[row2 + px0] + 2f * rawShore[row2 + px] + rawShore[row2 + px2]) * (1f / 16f);
                    pixels[pixIdx].g = Mathf.Clamp01(smoothed);
                }
            }

            _worldStaticMap.SetPixels(pixels);
            _worldStaticMap.Apply(false, false);
            _configured = true;
            _lastBlitValid = false;
        }

        public void UpdateWorldStaticRegion(
            CartographyWorldData data,
            int minTileX,
            int maxTileX,
            int minTileY,
            int maxTileY)
        {
            if (!_configured ||
                _worldStaticMap == null ||
                data == null ||
                data.Width != _worldWidth ||
                data.Height != _worldHeight)
            {
                ConfigureFromWorldData(data);
                return;
            }

            int staticRes = _worldStaticMap.width;
            int minTx = Mathf.Clamp(minTileX - 2, 0, _worldWidth);
            int maxTxExclusive = Mathf.Clamp(maxTileX + 3, minTx + 1, _worldWidth);
            int minTy = Mathf.Clamp(minTileY - 2, 0, _worldHeight);
            int maxTyExclusive = Mathf.Clamp(maxTileY + 3, minTy + 1, _worldHeight);

            int pxMin = Mathf.Clamp(Mathf.FloorToInt((minTx / (float)_worldWidth) * staticRes), 0, staticRes - 1);
            int pxMax = Mathf.Clamp(Mathf.CeilToInt((maxTxExclusive / (float)_worldWidth) * staticRes) - 1, pxMin, staticRes - 1);
            float vLow = 1f - (maxTyExclusive / (float)_worldHeight);
            float vHigh = 1f - (minTy / (float)_worldHeight);
            int pyMin = Mathf.Clamp(Mathf.FloorToInt(vLow * staticRes), 0, staticRes - 1);
            int pyMax = Mathf.Clamp(Mathf.CeilToInt(vHigh * staticRes) - 1, pyMin, staticRes - 1);

            int haloPxMin = Mathf.Max(0, pxMin - 1);
            int haloPxMax = Mathf.Min(staticRes - 1, pxMax + 1);
            int haloPyMin = Mathf.Max(0, pyMin - 1);
            int haloPyMax = Mathf.Min(staticRes - 1, pyMax + 1);

            int haloW = haloPxMax - haloPxMin + 1;
            int haloH = haloPyMax - haloPyMin + 1;
            int patchW = pxMax - pxMin + 1;
            int patchH = pyMax - pyMin + 1;

            float worldMinX = minTx - 2f;
            float worldMaxX = maxTxExclusive + 2f;
            float worldMinY = minTy - 2f;
            float worldMaxY = maxTyExclusive + 2f;

            var props = data.Props;
            List<int> regionCanopyProps = new List<int>(24);
            List<int> regionBridgeProps = new List<int>(4);
            for (int i = 0; i < props.Count; i++)
            {
                CartographyPropPlacement prop = props[i];
                float wxProp = prop.WorldPosition.x;
                float wyProp = -prop.WorldPosition.z;
                if (prop.Kind == CartographyPropKind.StoneBridge)
                {
                    float halfW = prop.SizeMeters.x * 0.5f + 2f;
                    float halfH = prop.SizeMeters.y * 0.5f + 2f;
                    if (wxProp + halfW >= worldMinX && wxProp - halfW <= worldMaxX &&
                        wyProp + halfH >= worldMinY && wyProp - halfH <= worldMaxY)
                    {
                        regionBridgeProps.Add(i);
                    }
                }

                if (!prop.CastsCanopyShadow)
                {
                    continue;
                }

                float radius = Mathf.Max(0.5f, prop.CanopyRadius);
                if (wxProp + radius >= worldMinX && wxProp - radius <= worldMaxX &&
                    wyProp + radius >= worldMinY && wyProp - radius <= worldMaxY)
                {
                    regionCanopyProps.Add(i);
                }
            }

            var lanterns = data.Lanterns;
            List<int> regionLanterns = new List<int>(16);
            for (int j = 0; j < lanterns.Count; j++)
            {
                CartographyLanternSource l = lanterns[j];
                float radius = Mathf.Max(0.5f, l.Radius);
                float lx = l.WorldXZ.x;
                float ly = -l.WorldXZ.y;
                if (lx + radius >= worldMinX && lx - radius <= worldMaxX &&
                    ly + radius >= worldMinY && ly - radius <= worldMaxY)
                {
                    regionLanterns.Add(j);
                }
            }

            Color[] haloPixels = new Color[haloW * haloH];
            float[] rawShore = new float[haloW * haloH];
            bool[] waterMask = new bool[haloW * haloH];

            for (int hy = 0; hy < haloH; hy++)
            {
                int py = haloPyMin + hy;
                float v = (py + 0.5f) / staticRes;
                float worldY = (1f - v) * _worldHeight;
                float wz = -worldY;
                int ty = Mathf.Clamp(Mathf.FloorToInt(worldY), 0, _worldHeight - 1);

                for (int hx = 0; hx < haloW; hx++)
                {
                    int px = haloPxMin + hx;
                    float u = (px + 0.5f) / staticRes;
                    float wx = u * _worldWidth;
                    int tx = Mathf.Clamp(Mathf.FloorToInt(wx), 0, _worldWidth - 1);

                    CartographyTile curTile = data.GetTile(tx, ty);
                    float minLandDist = EvaluatePixelLightingAndShore(
                        data,
                        wx,
                        wz,
                        worldY,
                        tx,
                        ty,
                        regionCanopyProps,
                        regionBridgeProps,
                        regionLanterns,
                        checkLandDist: curTile.IsWater,
                        out float canDark,
                        out float lanternGlow);

                    float shoreProx = curTile.IsWater ? Mathf.Clamp01(1f - minLandDist / 0.55f) : 1f;
                    int hIdx = hy * haloW + hx;
                    rawShore[hIdx] = shoreProx;
                    waterMask[hIdx] = curTile.IsWater;
                    haloPixels[hIdx] = new Color(
                        1f - canDark,
                        shoreProx,
                        Mathf.Clamp01(lanternGlow),
                        1f);
                }
            }

            Color[] patchPixels = new Color[patchW * patchH];
            for (int iy = 0; iy < patchH; iy++)
            {
                int py = pyMin + iy;
                int hy = py - haloPyMin;
                int hy0 = hy > 0 ? hy - 1 : 0;
                int hy2 = hy + 1 < haloH ? hy + 1 : haloH - 1;
                int row0 = hy0 * haloW;
                int row1 = hy * haloW;
                int row2 = hy2 * haloW;

                for (int ix = 0; ix < patchW; ix++)
                {
                    int px = pxMin + ix;
                    int hx = px - haloPxMin;
                    int hIdx = row1 + hx;
                    Color c = haloPixels[hIdx];

                    if (waterMask[hIdx])
                    {
                        int hx0 = hx > 0 ? hx - 1 : 0;
                        int hx2 = hx + 1 < haloW ? hx + 1 : haloW - 1;
                        float smoothed =
                            (rawShore[row0 + hx0] + 2f * rawShore[row0 + hx] + rawShore[row0 + hx2] +
                             2f * rawShore[row1 + hx0] + 4f * rawShore[hIdx] + 2f * rawShore[row1 + hx2] +
                             rawShore[row2 + hx0] + 2f * rawShore[row2 + hx] + rawShore[row2 + hx2]) * (1f / 16f);
                        c.g = Mathf.Clamp01(smoothed);
                    }

                    patchPixels[iy * patchW + ix] = c;
                }
            }

            _worldStaticMap.SetPixels(pxMin, pyMin, patchW, patchH, patchPixels);
            _worldStaticMap.Apply(false, false);
            _lastBlitValid = false;
        }

        private static float EvaluatePixelLightingAndShore(
            CartographyWorldData data,
            float wx,
            float wz,
            float worldY,
            int tx,
            int ty,
            List<int> canopyPropIndices,
            List<int> bridgeProps,
            List<int> lanternIndices,
            bool checkLandDist,
            out float canopyDarkness,
            out float lanternGlow)
        {
            var props = data.Props;
            var lanterns = data.Lanterns;
            CartographyTile curTile = data.GetTile(tx, ty);
            int width = data.Width;
            int height = data.Height;

            canopyDarkness = 0f;
            if (canopyPropIndices != null)
            {
                for (int k = 0; k < canopyPropIndices.Count; k++)
                {
                    CartographyPropPlacement prop = props[canopyPropIndices[k]];
                    float radius = Mathf.Max(0.5f, prop.CanopyRadius);
                    float dx = wx - prop.WorldPosition.x;
                    float dz = wz - prop.WorldPosition.z;
                    float distSq = dx * dx + dz * dz;
                    if (distSq >= radius * radius)
                    {
                        continue;
                    }

                    float dist = Mathf.Sqrt(distSq);
                    float t = Mathf.Clamp01((dist - radius * 0.25f) / (radius * 0.75f));
                    float smooth = t * t * (3f - 2f * t);
                    float blotch = (1f - smooth) * Mathf.Clamp01(prop.CanopyStrength);
                    if (blotch > canopyDarkness)
                    {
                        canopyDarkness = blotch;
                    }
                }
            }

            float minLandDist = curTile.IsWater ? 10f : 0f;
            float cliffAO = 0f;

            for (int nyOff = -1; nyOff <= 1; nyOff++)
            {
                int ny = ty + nyOff;
                if (ny < 0 || ny >= height) continue;

                for (int nxOff = -1; nxOff <= 1; nxOff++)
                {
                    int nx = tx + nxOff;
                    if (nx < 0 || nx >= width) continue;

                    CartographyTile nb = data.GetTile(nx, ny);
                    float cx = Mathf.Clamp(wx, nx, nx + 1f);
                    float cy = Mathf.Clamp(worldY, ny, ny + 1f);
                    float dx = wx - cx;
                    float dy = worldY - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);

                    if (checkLandDist && !nb.IsWater)
                    {
                        int sideX = nx + (wx < nx + 0.5f ? -1 : 1);
                        int sideY = ny + (worldY < ny + 0.5f ? -1 : 1);
                        bool horizWater = data.InBounds(sideX, ny) && data.GetTile(sideX, ny).IsWater;
                        bool vertWater = data.InBounds(nx, sideY) && data.GetTile(nx, sideY).IsWater;

                        float cornerRadius = (horizWater && vertWater) ? 0.34f : 0.14f;
                        float innerHalf = 0.5f - cornerRadius;
                        float ox = Mathf.Max(Mathf.Abs(wx - (nx + 0.5f)) - innerHalf, 0f);
                        float oy = Mathf.Max(Mathf.Abs(worldY - (ny + 0.5f)) - innerHalf, 0f);
                        float dShore = Mathf.Max(0f, Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(ox, oy), 0f) - cornerRadius);

                        if (dShore < minLandDist)
                        {
                            minLandDist = dShore;
                        }
                    }

                    if (nb.Elevation > curTile.Elevation + 0.25f && d < 0.95f)
                    {
                        float bias = ny < ty ? 0.36f : 0.24f;
                        float cAO = (1f - d / 0.95f) * bias;
                        if (cAO > cliffAO) cliffAO = cAO;
                    }
                }
            }

            canopyDarkness = Mathf.Clamp01(Mathf.Max(canopyDarkness, cliffAO));
            if (curTile.IsWater && curTile.CobbleWeight > 0.4f)
            {
                canopyDarkness = Mathf.Max(canopyDarkness, 0.42f);
            }
            else if (curTile.IsWater && bridgeProps != null && bridgeProps.Count > 0)
            {
                for (int bi = 0; bi < bridgeProps.Count; bi++)
                {
                    CartographyPropPlacement bridge = props[bridgeProps[bi]];
                    float halfSpanZ = bridge.SizeMeters.y * 0.5f + 0.25f;
                    if (Mathf.Abs(wz - bridge.WorldPosition.z) <= halfSpanZ)
                    {
                        float halfW = bridge.SizeMeters.x * 0.5f;
                        float dx = Mathf.Abs(wx - bridge.WorldPosition.x);
                        if (dx < halfW + 0.25f)
                        {
                            float spill = 1f - Mathf.Clamp01((dx - (halfW - 0.20f)) / 0.45f);
                            canopyDarkness = Mathf.Max(canopyDarkness, 0.24f * spill);
                        }
                    }
                }
            }

            lanternGlow = 0f;
            if (lanternIndices != null)
            {
                for (int j = 0; j < lanternIndices.Count; j++)
                {
                    CartographyLanternSource l = lanterns[lanternIndices[j]];
                    float radius = Mathf.Max(0.5f, l.Radius);
                    float dx = wx - l.WorldXZ.x;
                    float dz = wz - l.WorldXZ.y;
                    float distSq = dx * dx + dz * dz;
                    if (distSq >= radius * radius)
                    {
                        continue;
                    }

                    float falloff = Mathf.Clamp01(1f - Mathf.Sqrt(distSq) / radius);
                    lanternGlow += falloff * falloff * Mathf.Clamp01(l.Intensity);
                }
            }

            return minLandDist;
        }

        public void SetFogOfWarData(byte[] states, int width, int height, bool enabled)
        {
            if (!enabled || states == null || width <= 0 || height <= 0 || states.Length < width * height)
            {
                _fogOfWarEnabled = false;
                Shader.SetGlobalFloat(FogOfWarEnabledId, 0f);
                if (_fogOfWarTex == null)
                {
                    Shader.SetGlobalTexture(FogOfWarTexId, Texture2D.whiteTexture);
                }
                return;
            }

            const ulong fnvOffsetBasis = 14695981039346656037UL;
            const ulong fnvPrime = 1099511628211UL;
            ulong hash = fnvOffsetBasis;
            hash ^= (uint)width;
            hash *= fnvPrime;
            hash ^= (uint)height;
            hash *= fnvPrime;

            int count = width * height;
            for (int i = 0; i < count; i++)
            {
                hash ^= states[i];
                hash *= fnvPrime;
            }

            if (_fogOfWarTex != null &&
                _fogOfWarTex.width == width &&
                _fogOfWarTex.height == height &&
                _hasFogHash &&
                _lastFogHash == hash)
            {
                _fogOfWarEnabled = true;
                Shader.SetGlobalTexture(FogOfWarTexId, _fogOfWarTex);
                Shader.SetGlobalFloat(FogOfWarEnabledId, 1f);
                return;
            }

            if (_fogOfWarTex == null || _fogOfWarTex.width != width || _fogOfWarTex.height != height)
            {
                if (_fogOfWarTex != null)
                {
                    DestroySafe(_fogOfWarTex);
                }

                _fogOfWarTex = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
                {
                    name = "Bywater_FogOfWarTex",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            if (_fogPixelScratch == null || _fogPixelScratch.Length != count)
            {
                _fogPixelScratch = new Color32[count];
            }

            for (int ty = 0; ty < height; ty++)
            {
                int texY = (height - 1) - ty;
                int srcRow = ty * width;
                int dstRow = texY * width;
                for (int tx = 0; tx < width; tx++)
                {
                    byte s = states[srcRow + tx];
                    byte v = s == 0 ? (byte)0 : (s == 1 ? (byte)115 : (byte)255);
                    _fogPixelScratch[dstRow + tx] = new Color32(v, v, v, 255);
                }
            }

            _fogOfWarTex.SetPixels32(_fogPixelScratch);
            _fogOfWarTex.Apply(false, false);
            _lastFogHash = hash;
            _hasFogHash = true;
            _fogOfWarEnabled = true;

            Shader.SetGlobalTexture(FogOfWarTexId, _fogOfWarTex);
            Shader.SetGlobalFloat(FogOfWarEnabledId, 1f);
        }

        public void UpdateLightmap(float simTimeSeconds)
        {
            if (!_configured || _worldStaticMap == null)
            {
                ConfigureFromWorldData(CartographyWorldData.BuildBywaterProofLayout());
            }

            Vector4 bounds = WorldBounds;
            Shader.SetGlobalVector(TopDownLightmapBoundsId, bounds);
            Shader.SetGlobalTexture(WorldStaticMapId, _worldStaticMap);
            if (!_fogOfWarEnabled)
            {
                Shader.SetGlobalFloat(FogOfWarEnabledId, 0f);
            }
            else if (_fogOfWarTex != null)
            {
                Shader.SetGlobalTexture(FogOfWarTexId, _fogOfWarTex);
                Shader.SetGlobalFloat(FogOfWarEnabledId, 1f);
            }

            bool hasGpu = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
            if (hasGpu && EnsureGeneratorMaterial())
            {
                EnsureRenderTexture();

                if (_lastBlitValid &&
                    _lightmapRT != null &&
                    _lightmapRT.IsCreated() &&
                    Mathf.Approximately(_lastBlitSimTime, simTimeSeconds) &&
                    _lastBlitCloudColor == cloudShadowColor &&
                    _lastBlitCanopyColor == canopyShadowColor &&
                    Mathf.Approximately(_lastBlitCloudStrength, cloudStrength) &&
                    _lastBlitWorldWidth == _worldWidth &&
                    _lastBlitWorldHeight == _worldHeight)
                {
                    Shader.SetGlobalTexture(TopDownLightmapTexId, _lightmapRT);
                    return;
                }

                _generatorMaterial.SetFloat(SimTimeId, simTimeSeconds);
                _generatorMaterial.SetVector(WorldSizeId, new Vector4(_worldWidth, _worldHeight, 0f, 0f));
                _generatorMaterial.SetColor(CloudShadowColorId, cloudShadowColor);
                _generatorMaterial.SetColor(CanopyShadowColorId, canopyShadowColor);
                _generatorMaterial.SetFloat(CloudStrengthId, cloudStrength);
                _generatorMaterial.SetTexture(WorldStaticMapId, _worldStaticMap);

                RenderTexture prevActive = RenderTexture.active;
                Graphics.Blit(null, _lightmapRT, _generatorMaterial, 0);
                RenderTexture.active = prevActive;
                Shader.SetGlobalTexture(TopDownLightmapTexId, _lightmapRT);

                _lastBlitValid = true;
                _lastBlitSimTime = simTimeSeconds;
                _lastBlitCloudColor = cloudShadowColor;
                _lastBlitCanopyColor = canopyShadowColor;
                _lastBlitCloudStrength = cloudStrength;
                _lastBlitWorldWidth = _worldWidth;
                _lastBlitWorldHeight = _worldHeight;
            }
            else
            {
                _lastBlitValid = false;
                EnsureCpuFallbackTexture();
                Shader.SetGlobalTexture(TopDownLightmapTexId, _fallbackTexture);
            }
        }

        private static int[,] ComputeShoreBfsDistances(CartographyWorldData data, int width, int height)
        {
            int[,] dist = new int[width, height];
            Queue<int> queue = new Queue<int>(width * height / 4);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (!data.GetTile(x, y).IsWater)
                    {
                        dist[x, y] = 0;
                        queue.Enqueue(y * width + x);
                    }
                    else
                    {
                        dist[x, y] = int.MaxValue;
                    }
                }
            }

            int[] dx = { -1, 1, 0, 0 };
            int[] dy = { 0, 0, -1, 1 };
            while (queue.Count > 0)
            {
                int packed = queue.Dequeue();
                int cx = packed % width;
                int cy = packed / width;
                int nextDist = dist[cx, cy] + 1;

                for (int i = 0; i < 4; i++)
                {
                    int nx = cx + dx[i];
                    int ny = cy + dy[i];
                    if (nx < 0 || nx >= width || ny < 0 || ny >= height)
                    {
                        continue;
                    }

                    if (nextDist < dist[nx, ny])
                    {
                        dist[nx, ny] = nextDist;
                        queue.Enqueue(ny * width + nx);
                    }
                }
            }

            return dist;
        }

        private static void InsertIntoBuckets(
            List<int>[] buckets,
            int bucketsX,
            int bucketsY,
            float bucketSize,
            float wx,
            float wy,
            float radius,
            int itemIndex)
        {
            int minBx = Mathf.Clamp(Mathf.FloorToInt((wx - radius) / bucketSize), 0, bucketsX - 1);
            int maxBx = Mathf.Clamp(Mathf.FloorToInt((wx + radius) / bucketSize), 0, bucketsX - 1);
            int minBy = Mathf.Clamp(Mathf.FloorToInt((wy - radius) / bucketSize), 0, bucketsY - 1);
            int maxBy = Mathf.Clamp(Mathf.FloorToInt((wy + radius) / bucketSize), 0, bucketsY - 1);

            for (int by = minBy; by <= maxBy; by++)
            {
                for (int bx = minBx; bx <= maxBx; bx++)
                {
                    int idx = by * bucketsX + bx;
                    if (buckets[idx] == null)
                    {
                        buckets[idx] = new List<int>(8);
                    }
                    buckets[idx].Add(itemIndex);
                }
            }
        }

        private void EnsureRenderTexture()
        {
            int desiredRes = Mathf.Max(_worldWidth, _worldHeight) > 32 ? 512 : LightmapResolution;
            if (_lightmapRT != null && _lightmapRT.IsCreated() && _lightmapRT.width == desiredRes)
            {
                return;
            }

            if (_lightmapRT != null)
            {
                _lightmapRT.Release();
                DestroySafe(_lightmapRT);
                _lightmapRT = null;
            }

            RenderTextureFormat fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                ? RenderTextureFormat.ARGBHalf
                : RenderTextureFormat.ARGB32;

            _lightmapRT = new RenderTexture(desiredRes, desiredRes, 0, fmt, RenderTextureReadWrite.Linear)
            {
                name = "Bywater_TopDownLightmap_RT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                autoGenerateMips = false
            };
            _lightmapRT.Create();
        }

        private bool EnsureGeneratorMaterial()
        {
            if (_generatorMaterial != null)
            {
                return true;
            }

            Shader shader = Shader.Find(GeneratorShaderName);
            if (shader == null || !shader.isSupported)
            {
                return false;
            }

            _generatorMaterial = new Material(shader)
            {
                name = "Runtime_TopDownLightmapGen_Mat",
                hideFlags = HideFlags.HideAndDontSave
            };
            return true;
        }

        private void EnsureCpuFallbackTexture()
        {
            if (_fallbackTexture != null)
            {
                return;
            }

            _fallbackTexture = new Texture2D(64, 64, TextureFormat.RGBA32, false, true)
            {
                name = "Bywater_TopDownLightmap_Fallback",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color[] pixels = new Color[64 * 64];
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    pixels[y * 64 + x] = new Color(1f, 1f, 1f, 0f);
                }
            }
            _fallbackTexture.SetPixels(pixels);
            _fallbackTexture.Apply(false, false);
        }

        private void ReleaseResources()
        {
            if (_lightmapRT != null)
            {
                _lightmapRT.Release();
                DestroySafe(_lightmapRT);
                _lightmapRT = null;
            }

            if (_worldStaticMap != null)
            {
                DestroySafe(_worldStaticMap);
                _worldStaticMap = null;
            }

            if (_fogOfWarTex != null)
            {
                DestroySafe(_fogOfWarTex);
                _fogOfWarTex = null;
            }

            if (_generatorMaterial != null)
            {
                DestroySafe(_generatorMaterial);
                _generatorMaterial = null;
            }

            if (_fallbackTexture != null)
            {
                DestroySafe(_fallbackTexture);
                _fallbackTexture = null;
            }

            _fogPixelScratch = null;
            _lastFogHash = 0UL;
            _hasFogHash = false;
            _fogOfWarEnabled = false;
            Shader.SetGlobalFloat(FogOfWarEnabledId, 0f);
            _configured = false;
            _lastBlitValid = false;
        }

        private static void DestroySafe(UnityEngine.Object obj)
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
    }
}
