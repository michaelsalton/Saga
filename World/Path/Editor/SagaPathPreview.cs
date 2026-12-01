using System.Collections.Generic;
using Saga.World;
using UnityEditor;
using UnityEngine;

namespace Saga.World.Editor
{
    // traces the footprint a path would stamp: the same distance-to-centreline field the stamp measures, sampled on a grid near the path and contoured with marching squares, so sharp corners and joined splines draw the way they'll be stamped
    class SagaPathPreview
    {
        // metres between grid nodes; the stamp works at about 0.5 m on a 2049 terrain, so this matches what it can show
        const float CellSize = 0.5f;
        // nodes are computed in square tiles, and only tiles a segment can reach are visited
        const int TileCells = 32;
        // lifted off the ground so the lines don't flicker in and out of the terrain they lie on
        const float Lift = 0.05f;
        // the stamp's edge wobble wavelength, from SagaTerrainData.Paths.cs; changing one alone moves the preview off the stamp
        const float EdgeNoiseWavelength = 7f;

        public Vector3[][] Centrelines = new Vector3[0][];
        public Vector3[] DirtEdge = new Vector3[0];
        public Vector3[] ShoulderEdge = new Vector3[0];
        public Vector3[] BankEdge = new Vector3[0];

        // what the current trace was made from
        SagaPath.Profile tracedProfile;
        uint tracedKey;
        bool traced;

        // a point's nearest claim: metres to the centreline, and the half-width and taper interpolated there
        struct Claim
        {
            public float distance;
            public float halfWidth;
            public float taper;
            public int centreline;
        }

        public void RefreshIfNeeded(SagaPath path)
        {
            uint key = InputKey(path);
            if (traced && key == tracedKey && tracedProfile.Equals(path.CurrentProfile))
                return;
            traced = true;
            tracedKey = key;
            tracedProfile = path.CurrentProfile;
            Trace(path);
        }

        // everything besides the profile that changes the trace: the spline, the terrain's place, and other paths whose ends this one may join
        static uint InputKey(SagaPath path)
        {
            uint key = path.CurrentSplineSignature;
            key = key * 31u + path.BuiltSplineSignature;
            SagaTerrain terrain = path.CurrentTerrain;
            if (terrain == null)
                return key;
            key = key * 31u + (uint)terrain.GetEntityId().GetHashCode();
            key = key * 31u + (uint)terrain.transform.position.GetHashCode();
            if (terrain.Data == null)
                return key;
            foreach (SagaPath otherPath in terrain.Data.RegisteredPaths)
            {
                if (otherPath != null && otherPath != path)
                    key = key * 31u + otherPath.BuiltSplineSignature;
            }
            return key;
        }

        void Trace(SagaPath path)
        {
            SagaPath.Profile profile = path.CurrentProfile;
            SagaTerrain terrain = path.CurrentTerrain;
            List<SagaPath.Centreline> centrelines = path.PreviewCentrelines(CellSize);
            float groundFallback = path.transform.position.y;

            Centrelines = new Vector3[centrelines.Count][];
            for (int i = 0; i < centrelines.Count; i++)
            {
                Vector2[] points = centrelines[i].points;
                Centrelines[i] = new Vector3[points.Length];
                for (int j = 0; j < points.Length; j++)
                    Centrelines[i][j] = OnGround(terrain, points[j], groundFallback);
            }

            bool hasShoulder = profile.shoulderWidth > 0f && profile.paintSlot == SagaTerrainData.PaintSlotCount;
            float outerReach = Mathf.Max(profile.bankWidth, hasShoulder ? profile.shoulderWidth : 0f) + profile.edgeNoise + profile.junctionBlend + CellSize;
            float tileSize = TileCells * CellSize;

            // each tile lists the segments that can reach it, so a node only measures against nearby ones
            var tiles = new Dictionary<Vector2Int, List<Vector2Int>>();
            for (int centrelineIndex = 0; centrelineIndex < centrelines.Count; centrelineIndex++)
            {
                SagaPath.Centreline centreline = centrelines[centrelineIndex];
                for (int segment = 0; segment < centreline.points.Length - 1; segment++)
                {
                    Vector2 start = centreline.points[segment];
                    Vector2 end = centreline.points[segment + 1];
                    float reach = Mathf.Max(centreline.halfWidths[segment], centreline.halfWidths[segment + 1]) + outerReach;
                    int minTileX = Mathf.FloorToInt((Mathf.Min(start.x, end.x) - reach) / tileSize);
                    int maxTileX = Mathf.FloorToInt((Mathf.Max(start.x, end.x) + reach) / tileSize);
                    int minTileZ = Mathf.FloorToInt((Mathf.Min(start.y, end.y) - reach) / tileSize);
                    int maxTileZ = Mathf.FloorToInt((Mathf.Max(start.y, end.y) + reach) / tileSize);
                    for (int tileZ = minTileZ; tileZ <= maxTileZ; tileZ++)
                    {
                        for (int tileX = minTileX; tileX <= maxTileX; tileX++)
                        {
                            var tile = new Vector2Int(tileX, tileZ);
                            if (!tiles.TryGetValue(tile, out List<Vector2Int> segments))
                                tiles[tile] = segments = new List<Vector2Int>();
                            segments.Add(new Vector2Int(centrelineIndex, segment));
                        }
                    }
                }
            }

            // the stamp's noise runs in the terrain's corner space, so the preview has to read it at the same coordinates
            bool hasNoise = terrain != null && terrain.Data != null && profile.edgeNoise > 0f;
            Vector2 terrainCorner = Vector2.zero;
            if (hasNoise)
            {
                float halfSize = terrain.Data.Size * 0.5f;
                terrainCorner = new Vector2(terrain.transform.position.x - halfSize, terrain.transform.position.z - halfSize);
            }

            int nodesPerSide = TileCells + 1;
            var dirtField = new float[nodesPerSide * nodesPerSide];
            var shoulderField = new float[nodesPerSide * nodesPerSide];
            var bankField = new float[nodesPerSide * nodesPerSide];
            var dirtLines = new List<Vector2>();
            var shoulderLines = new List<Vector2>();
            var bankLines = new List<Vector2>();

            foreach (KeyValuePair<Vector2Int, List<Vector2Int>> tile in tiles)
            {
                var tileOrigin = new Vector2(tile.Key.x * tileSize, tile.Key.y * tileSize);
                for (int nodeZ = 0; nodeZ < nodesPerSide; nodeZ++)
                {
                    for (int nodeX = 0; nodeX < nodesPerSide; nodeX++)
                    {
                        Vector2 node = tileOrigin + new Vector2(nodeX, nodeZ) * CellSize;
                        Measure(node, tile.Value, centrelines, profile.junctionBlend, out float distance, out float halfWidth, out float taper);
                        if (hasNoise)
                        {
                            Vector2 corner = node - terrainCorner;
                            float noise = Mathf.PerlinNoise(corner.x / EdgeNoiseWavelength, corner.y / EdgeNoiseWavelength) * 2f - 1f;
                            distance = Mathf.Max(0f, distance + noise * profile.edgeNoise);
                        }
                        int index = nodeZ * nodesPerSide + nodeX;
                        // each field is negative inside its edge and crosses zero on it, which is the line marching squares traces
                        dirtField[index] = distance - halfWidth;
                        shoulderField[index] = distance - (halfWidth + profile.shoulderWidth * taper);
                        bankField[index] = distance - (halfWidth + profile.bankWidth);
                    }
                }
                Contour(dirtField, tileOrigin, dirtLines);
                if (hasShoulder)
                    Contour(shoulderField, tileOrigin, shoulderLines);
                Contour(bankField, tileOrigin, bankLines);
            }

            DirtEdge = Lift3D(terrain, dirtLines, groundFallback);
            ShoulderEdge = Lift3D(terrain, shoulderLines, groundFallback);
            BankEdge = Lift3D(terrain, bankLines, groundFallback);
        }

        // the stamp's measure: nearest claim and nearest from another centreline, merged by the same smooth minimum where they meet
        static void Measure(Vector2 node, List<Vector2Int> segments, List<SagaPath.Centreline> centrelines, float junctionBlend, out float distance, out float halfWidth, out float taper)
        {
            var first = new Claim { distance = float.MaxValue, centreline = -1 };
            var second = new Claim { distance = float.MaxValue, centreline = -1 };
            foreach (Vector2Int reference in segments)
            {
                SagaPath.Centreline centreline = centrelines[reference.x];
                int segment = reference.y;
                Vector2 start = centreline.points[segment];
                Vector2 along = centreline.points[segment + 1] - start;
                float lengthSquared = along.sqrMagnitude;
                float fraction = lengthSquared > 1e-8f ? Mathf.Clamp01(Vector2.Dot(node - start, along) / lengthSquared) : 0f;
                var claim = new Claim
                {
                    distance = Vector2.Distance(node, start + along * fraction),
                    halfWidth = Mathf.Lerp(centreline.halfWidths[segment], centreline.halfWidths[segment + 1], fraction),
                    taper = Mathf.Lerp(centreline.tapers[segment], centreline.tapers[segment + 1], fraction),
                    centreline = reference.x,
                };
                if (claim.centreline == first.centreline)
                {
                    if (claim.distance < first.distance) first = claim;
                }
                else if (claim.distance < first.distance)
                {
                    second = first;
                    first = claim;
                }
                else if (claim.centreline == second.centreline)
                {
                    if (claim.distance < second.distance) second = claim;
                }
                else if (claim.distance < second.distance)
                {
                    second = claim;
                }
            }

            distance = first.distance;
            halfWidth = first.halfWidth;
            taper = first.taper;
            if (second.centreline < 0)
                return;
            float blend = Mathf.Max(junctionBlend, 1e-3f);
            float mix = Mathf.Clamp01(0.5f + 0.5f * (second.distance - first.distance) / blend);
            distance = Mathf.Lerp(second.distance, first.distance, mix) - blend * mix * (1f - mix);
            halfWidth = Mathf.Lerp(second.halfWidth, first.halfWidth, mix);
            taper = Mathf.Lerp(second.taper, first.taper, mix);
        }

        // marching squares: each cell's corners are inside (negative) or outside, and the zero crossing on each edge it spans is found by linear interpolation; output is segment pairs
        static void Contour(float[] field, Vector2 tileOrigin, List<Vector2> lines)
        {
            int nodesPerSide = TileCells + 1;
            var crossings = new Vector2[4];
            for (int cellZ = 0; cellZ < TileCells; cellZ++)
            {
                for (int cellX = 0; cellX < TileCells; cellX++)
                {
                    // corners counter-clockwise from the bottom left, so edge k runs from corner k to corner k + 1
                    float bottomLeft = field[cellZ * nodesPerSide + cellX];
                    float bottomRight = field[cellZ * nodesPerSide + cellX + 1];
                    float topRight = field[(cellZ + 1) * nodesPerSide + cellX + 1];
                    float topLeft = field[(cellZ + 1) * nodesPerSide + cellX];
                    Vector2 origin = tileOrigin + new Vector2(cellX, cellZ) * CellSize;

                    int count = 0;
                    if (Crosses(bottomLeft, bottomRight)) crossings[count++] = origin + new Vector2(Zero(bottomLeft, bottomRight), 0f) * CellSize;
                    if (Crosses(bottomRight, topRight)) crossings[count++] = origin + new Vector2(1f, Zero(bottomRight, topRight)) * CellSize;
                    if (Crosses(topRight, topLeft)) crossings[count++] = origin + new Vector2(1f - Zero(topRight, topLeft), 1f) * CellSize;
                    if (Crosses(topLeft, bottomLeft)) crossings[count++] = origin + new Vector2(0f, 1f - Zero(topLeft, bottomLeft)) * CellSize;

                    if (count == 2)
                    {
                        lines.Add(crossings[0]);
                        lines.Add(crossings[1]);
                    }
                    else if (count == 4)
                    {
                        // a saddle: opposite corners agree, and the cell's centre decides which pair is joined through it
                        bool centreInside = (bottomLeft + bottomRight + topRight + topLeft) * 0.25f < 0f;
                        bool bottomLeftInside = bottomLeft < 0f;
                        if (centreInside == bottomLeftInside)
                        {
                            // bottom-left and top-right connect through the centre, so the other two corners are cut off on their own
                            lines.Add(crossings[0]);
                            lines.Add(crossings[1]);
                            lines.Add(crossings[2]);
                            lines.Add(crossings[3]);
                        }
                        else
                        {
                            lines.Add(crossings[3]);
                            lines.Add(crossings[0]);
                            lines.Add(crossings[1]);
                            lines.Add(crossings[2]);
                        }
                    }
                }
            }
        }

        static bool Crosses(float from, float to)
        {
            return (from < 0f) != (to < 0f);
        }

        // where between two nodes the field reaches zero, 0 at the first and 1 at the second
        static float Zero(float from, float to)
        {
            return from / (from - to);
        }

        static Vector3[] Lift3D(SagaTerrain terrain, List<Vector2> points, float groundFallback)
        {
            var lifted = new Vector3[points.Count];
            for (int i = 0; i < points.Count; i++)
                lifted[i] = OnGround(terrain, points[i], groundFallback);
            return lifted;
        }

        // on the ground when there's a built terrain under it, otherwise at the path object's height
        static Vector3 OnGround(SagaTerrain terrain, Vector2 point, float groundFallback)
        {
            var world = new Vector3(point.x, groundFallback, point.y);
            if (terrain != null && terrain.Contains(world))
                world.y = terrain.SampleHeight(world) + Lift;
            return world;
        }
    }
}
