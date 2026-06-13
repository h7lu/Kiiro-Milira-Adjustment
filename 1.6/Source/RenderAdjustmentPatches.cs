using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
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

    public static class RenderAdjustmentUtility
    {
        private static readonly Dictionary<string, RenderAdjustmentDef> DefsByRace = new Dictionary<string, RenderAdjustmentDef>();
        private static readonly ConditionalWeakTable<PawnRenderNode, CachedNodeKind> NodeKindCache = new ConditionalWeakTable<PawnRenderNode, CachedNodeKind>();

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

        private static RenderTransformSet SetForNode(RenderAdjustmentDef def, PawnRenderNode node)
        {
            NodeKind kind = KindFor(node);
            if (kind == NodeKind.Hair)
            {
                return def.head;
            }

            if (kind == NodeKind.HeadApparel)
            {
                return def.head;
            }

            if (kind == NodeKind.BodyApparel)
            {
                return def.body;
            }

            if (kind == NodeKind.HeadAddon)
            {
                return def.head;
            }

            if (kind == NodeKind.BodyAddon)
            {
                return def.body;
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
            if (NodeKindCache.TryGetValue(node, out CachedNodeKind cached))
            {
                return cached.Kind;
            }

            NodeKind kind = ComputeKind(node);
            NodeKindCache.Add(node, new CachedNodeKind(kind));
            return kind;
        }

        private static NodeKind ComputeKind(PawnRenderNode node)
        {
            if (node.apparel != null)
            {
                return UnderTag(node, "ApparelHead") ? NodeKind.HeadApparel : NodeKind.BodyApparel;
            }

            string tag = TagName(node);
            string label = node.Props.debugLabel ?? string.Empty;
            string typeName = node.GetType().FullName ?? string.Empty;

            if (LooksLikeHair(label) || LooksLikeHair(typeName))
            {
                if (UnderTag(node, "Head"))
                {
                    return NodeKind.Hair;
                }
            }

            if (tag == "Head")
            {
                return NodeKind.Head;
            }

            if (UnderTag(node, "ApparelHead"))
            {
                return NodeKind.HeadApparel;
            }

            if (UnderTag(node, "Head"))
            {
                return typeName.IndexOf("BodyAddon", StringComparison.OrdinalIgnoreCase) >= 0 ? NodeKind.HeadAddon : NodeKind.Head;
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
                return typeName.IndexOf("BodyAddon", StringComparison.OrdinalIgnoreCase) >= 0 ? NodeKind.BodyAddon : NodeKind.Body;
            }

            return NodeKind.None;
        }

        private static bool LooksLikeHair(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            return value.IndexOf("hair", StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("ahoge", StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("beard", StringComparison.OrdinalIgnoreCase) >= 0;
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

        private sealed class CachedNodeKind
        {
            public CachedNodeKind(NodeKind kind)
            {
                Kind = kind;
            }

            public NodeKind Kind { get; }
        }
    }
}
