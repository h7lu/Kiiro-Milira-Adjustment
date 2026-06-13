using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace KiiroMiliraAdjustment
{
    [HarmonyPatch(typeof(PawnRenderTree), "TryGetMatrix")]
    public static class PawnRenderTree_TryGetMatrix_AdjustmentPatch
    {
        public static void Postfix(PawnRenderNode node, PawnDrawParms parms, ref Matrix4x4 matrix, bool __result)
        {
            if (!__result || !RenderAdjustmentUtility.TryGetTransform(node, parms, out DirectionalRenderTransform transform) || !transform.HasMatrixAdjustment)
            {
                return;
            }
            matrix *= RenderAdjustmentUtility.MatrixFor(transform);
        }
    }

    [HarmonyPatch]
    public static class PawnRenderNode_GetMesh_AdjustmentPatch
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PawnRenderNode), "GetMesh", new[] { typeof(PawnDrawParms) });
            foreach (Type type in typeof(PawnRenderNode).AllSubclassesNonAbstract())
            {
                MethodInfo method = AccessTools.DeclaredMethod(type, "GetMesh", new[] { typeof(PawnDrawParms) });
                if (method != null)
                {
                    yield return method;
                }
            }
        }

        public static void Postfix(PawnRenderNode __instance, PawnDrawParms parms, ref Mesh __result)
        {
            if (__result == null || !RenderAdjustmentUtility.TryGetTransform(__instance, parms, out DirectionalRenderTransform transform) || transform.quadWarp == null || !transform.quadWarp.Active)
            {
                return;
            }
            __result = RenderAdjustmentUtility.WarpedMesh(__result, transform.quadWarp);
        }
    }

    public static class RenderAdjustmentUtility
    {
        private static readonly Dictionary<string, RenderAdjustmentDef> DefsByRace = new Dictionary<string, RenderAdjustmentDef>();
        private static readonly Dictionary<string, Mesh> MeshCache = new Dictionary<string, Mesh>();
        private static readonly Type AlienBodyAddonNodeType = AccessTools.TypeByName("AlienRace.AlienPawnRenderNode_BodyAddon");
        private static readonly FieldInfo AlienBodyAddonPropsField = AlienBodyAddonNodeType != null ? AccessTools.Field(AlienBodyAddonNodeType, "props") : null;
        private static readonly Type AlienBodyAddonPropsType = AccessTools.TypeByName("AlienRace.AlienPawnRenderNodeProperties_BodyAddon");
        private static readonly Type AlienBodyAddonType = AccessTools.TypeByName("AlienRace.AlienPartGenerator+BodyAddon");
        private static readonly FieldInfo AlienBodyAddonAddonField = AlienBodyAddonPropsType != null ? AccessTools.Field(AlienBodyAddonPropsType, "addon") : null;
        private static readonly FieldInfo AlienBodyAddonNameField = AlienBodyAddonType != null ? AccessTools.Field(AlienBodyAddonType, "name") : null;
        private static readonly FieldInfo AlienBodyAddonAlignWithHeadField = AlienBodyAddonType != null ? AccessTools.Field(AlienBodyAddonType, "alignWithHead") : null;

        static RenderAdjustmentUtility()
        {
            foreach (RenderAdjustmentDef def in DefDatabase<RenderAdjustmentDef>.AllDefsListForReading)
            {
                if (def.raceDefNames == null)
                {
                    continue;
                }
                foreach (string raceDefName in def.raceDefNames)
                {
                    if (!raceDefName.NullOrEmpty())
                    {
                        DefsByRace[raceDefName] = def;
                    }
                }
            }
        }

        public static bool TryGetTransform(PawnRenderNode node, PawnDrawParms parms, out DirectionalRenderTransform transform)
        {
            transform = null;
            if (node == null || parms.pawn == null || parms.pawn.def == null)
            {
                return false;
            }
            if (!DefsByRace.TryGetValue(parms.pawn.def.defName, out RenderAdjustmentDef def))
            {
                return false;
            }
            if (parms.Portrait && !def.applyToPortraits)
            {
                return false;
            }
            RenderTransformSet set = SetForNode(def, node);
            if (set == null)
            {
                return false;
            }
            transform = set.For(parms.facing);
            return transform != null;
        }

        public static Matrix4x4 MatrixFor(DirectionalRenderTransform transform)
        {
            Matrix4x4 shear = Matrix4x4.identity;
            shear.m02 = transform.shearX;
            shear.m20 = transform.shearZ;

            Vector3 offset = new Vector3(transform.offset.x, 0f, transform.offset.y);
            Vector3 pivot = new Vector3(transform.pivot.x, 0f, transform.pivot.y);
            Vector3 scale = new Vector3(transform.scale.x, 1f, transform.scale.y);

            return Matrix4x4.Translate(offset)
                * Matrix4x4.Translate(pivot)
                * Matrix4x4.Rotate(Quaternion.AngleAxis(transform.rotation, Vector3.up))
                * shear
                * Matrix4x4.Scale(scale)
                * Matrix4x4.Translate(-pivot);
        }

        public static Mesh WarpedMesh(Mesh original, QuadWarp warp)
        {
            string key = original.GetInstanceID() + "|" + warp.northWest + "|" + warp.northEast + "|" + warp.southWest + "|" + warp.southEast;
            if (MeshCache.TryGetValue(key, out Mesh cached))
            {
                return cached;
            }

            Mesh mesh = UnityEngine.Object.Instantiate(original);
            Vector3[] vertices = mesh.vertices;
            if (vertices.Length == 0)
            {
                MeshCache[key] = mesh;
                return mesh;
            }

            Bounds bounds = original.bounds;
            float width = Mathf.Max(bounds.size.x, 0.0001f);
            float height = Mathf.Max(bounds.size.z, 0.0001f);
            for (int i = 0; i < vertices.Length; i++)
            {
                float u = Mathf.Clamp01((vertices[i].x - bounds.min.x) / width);
                float v = Mathf.Clamp01((vertices[i].z - bounds.min.z) / height);
                Vector2 south = Vector2.Lerp(warp.southWest, warp.southEast, u);
                Vector2 north = Vector2.Lerp(warp.northWest, warp.northEast, u);
                Vector2 offset = Vector2.Lerp(south, north, v);
                vertices[i].x += offset.x;
                vertices[i].z += offset.y;
            }
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            MeshCache[key] = mesh;
            return mesh;
        }

        private static RenderTransformSet SetForNode(RenderAdjustmentDef def, PawnRenderNode node)
        {
            NodeKind kind = KindFor(node);
            if (kind == NodeKind.Hair)
            {
                return def.hair ?? def.head;
            }
            if (kind == NodeKind.HeadApparel)
            {
                return def.headApparel ?? def.head;
            }
            if (kind == NodeKind.BodyApparel)
            {
                return def.bodyApparel ?? def.body;
            }
            if (kind == NodeKind.HeadAddon)
            {
                return def.headAddon ?? def.hair ?? def.head;
            }
            if (kind == NodeKind.BodyAddon)
            {
                return def.bodyAddon ?? def.body;
            }
            if (kind == NodeKind.Head)
            {
                return def.head;
            }
            if (kind == NodeKind.Body)
            {
                return def.body;
            }
            return null;
        }

        private static NodeKind KindFor(PawnRenderNode node)
        {
            if (node.apparel != null)
            {
                return UnderTag(node, "ApparelHead") || WorkerName(node).Contains("Apparel_Head") ? NodeKind.HeadApparel : NodeKind.BodyApparel;
            }

            if (IsAlienBodyAddon(node, out bool alignWithHead, out string addonName))
            {
                if (LooksLikeHair(addonName))
                {
                    return NodeKind.Hair;
                }
                return alignWithHead ? NodeKind.HeadAddon : NodeKind.BodyAddon;
            }

            string tag = TagName(node);
            string label = (node.Props.debugLabel ?? string.Empty).ToLowerInvariant();
            string typeName = node.GetType().FullName ?? string.Empty;

            if (tag == "Head")
            {
                return NodeKind.Head;
            }
            if (LooksLikeHair(label) || typeName.Contains("Hair") || typeName.Contains("Beard"))
            {
                return NodeKind.Hair;
            }
            if (UnderTag(node, "ApparelHead"))
            {
                return NodeKind.HeadApparel;
            }
            if (UnderTag(node, "Head"))
            {
                return NodeKind.Head;
            }
            if (tag == "Body")
            {
                return NodeKind.Body;
            }
            if (UnderTag(node, "ApparelBody"))
            {
                return NodeKind.BodyApparel;
            }
            if (UnderTag(node, "Body"))
            {
                return NodeKind.Body;
            }
            return NodeKind.None;
        }

        private static bool IsAlienBodyAddon(PawnRenderNode node, out bool alignWithHead, out string addonName)
        {
            alignWithHead = false;
            addonName = string.Empty;
            if (AlienBodyAddonNodeType == null || !AlienBodyAddonNodeType.IsInstanceOfType(node))
            {
                return false;
            }
            object props = AlienBodyAddonPropsField?.GetValue(node);
            object addon = props != null ? AlienBodyAddonAddonField?.GetValue(props) : null;
            if (addon == null)
            {
                return true;
            }
            object name = AlienBodyAddonNameField?.GetValue(addon);
            addonName = name as string ?? string.Empty;
            object align = AlienBodyAddonAlignWithHeadField?.GetValue(addon);
            alignWithHead = align is bool && (bool)align;
            return true;
        }

        private static bool LooksLikeHair(string value)
        {
            string lower = (value ?? string.Empty).ToLowerInvariant();
            return lower.Contains("hair") || lower.Contains("ahoge") || lower.Contains("beard");
        }

        private static string WorkerName(PawnRenderNode node)
        {
            Type workerClass = node.Props.workerClass;
            return workerClass != null ? workerClass.FullName ?? workerClass.Name : string.Empty;
        }

        private static bool UnderTag(PawnRenderNode node, string tag)
        {
            for (PawnRenderNode current = node; current != null; current = current.parent)
            {
                if (TagName(current) == tag)
                {
                    return true;
                }
            }
            return false;
        }

        private static string TagName(PawnRenderNode node)
        {
            return node.Props.tagDef != null ? node.Props.tagDef.defName : string.Empty;
        }

        private enum NodeKind
        {
            None,
            Body,
            Head,
            Hair,
            BodyApparel,
            HeadApparel,
            BodyAddon,
            HeadAddon
        }
    }
}
