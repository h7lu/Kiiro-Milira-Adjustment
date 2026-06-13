using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace KiiroMiliraAdjustment
{
    public class RenderAdjustmentDef : Def
    {
        public List<string> raceDefNames = new List<string>();
        public bool applyToPortraits = true;
        public RenderTransformSet body;
        public RenderTransformSet head;
        public RenderTransformSet hair;
        public RenderTransformSet bodyApparel;
        public RenderTransformSet headApparel;
        public RenderTransformSet bodyAddon;
        public RenderTransformSet headAddon;
    }

    public class RenderTransformSet
    {
        public DirectionalRenderTransform north;
        public DirectionalRenderTransform south;
        public DirectionalRenderTransform east;
        public DirectionalRenderTransform west;

        public DirectionalRenderTransform For(Rot4 facing)
        {
            if (facing == Rot4.North)
            {
                return north;
            }
            if (facing == Rot4.South)
            {
                return south;
            }
            if (facing == Rot4.East)
            {
                return east;
            }
            if (facing == Rot4.West)
            {
                if (west != null)
                {
                    return west;
                }
                return east != null ? east.MirroredHorizontal() : null;
            }
            return null;
        }
    }

    public class DirectionalRenderTransform
    {
        public Vector2 offset = Vector2.zero;
        public Vector2 pivot = Vector2.zero;
        public Vector2 scale = Vector2.one;
        public float rotation;
        public float shearX;
        public float shearZ;
        public QuadWarp quadWarp;

        public bool HasMatrixAdjustment
        {
            get
            {
                return offset != Vector2.zero || pivot != Vector2.zero || scale != Vector2.one || rotation != 0f || shearX != 0f || shearZ != 0f;
            }
        }

        public DirectionalRenderTransform MirroredHorizontal()
        {
            DirectionalRenderTransform result = new DirectionalRenderTransform();
            result.offset = new Vector2(-offset.x, offset.y);
            result.pivot = new Vector2(-pivot.x, pivot.y);
            result.scale = scale;
            result.rotation = -rotation;
            result.shearX = -shearX;
            result.shearZ = -shearZ;
            result.quadWarp = quadWarp != null ? quadWarp.MirroredHorizontal() : null;
            return result;
        }
    }

    public class QuadWarp
    {
        public Vector2 northWest = Vector2.zero;
        public Vector2 northEast = Vector2.zero;
        public Vector2 southWest = Vector2.zero;
        public Vector2 southEast = Vector2.zero;

        public bool Active
        {
            get
            {
                return northWest != Vector2.zero || northEast != Vector2.zero || southWest != Vector2.zero || southEast != Vector2.zero;
            }
        }

        public QuadWarp MirroredHorizontal()
        {
            return new QuadWarp
            {
                northWest = Mirror(northEast),
                northEast = Mirror(northWest),
                southWest = Mirror(southEast),
                southEast = Mirror(southWest)
            };
        }

        private static Vector2 Mirror(Vector2 value)
        {
            return new Vector2(-value.x, value.y);
        }
    }
}
