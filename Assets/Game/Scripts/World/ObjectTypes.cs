using System;
using UnityEngine;

namespace GroundingGame.World
{
    public enum ColorTag
    {
        None = 0,
        Blue = 1,
        Red = 2,
        Green = 3,
        Yellow = 4,
        White = 5,
        Purple = 6,
        Orange = 7
    }

    public enum ShapeTag
    {
        None = 0,
        Cube = 1,
        Sphere = 2,
        Cylinder = 3,
        Capsule = 4,
        Flat = 5
    }

    public enum SizeTag
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    public enum CategoryTag
    {
        None = 0,
        Produce = 1,
        Tool = 2,
        Container = 3,
        Crystal = 4,
        Machinery = 5,
        Livestock = 6,
        Decor = 7
    }

    /// <summary>
    /// The attributes the alien can actually perceive about an object. Its guesses about what a
    /// taught word means generalize along exactly one of these, which is why teaching "cube" on a
    /// blue cube can end up meaning "anything blue".
    /// </summary>
    [Serializable]
    public class ObjectDescriptor
    {
        public ColorTag color = ColorTag.None;
        public ShapeTag shape = ShapeTag.None;
        public SizeTag size = SizeTag.Medium;
        public CategoryTag category = CategoryTag.None;

        [Tooltip("How strongly this object grabs the alien's attention when it has no idea what a word means.")]
        [Range(0f, 1f)]
        public float salience = 0.3f;

        public ObjectDescriptor() { }

        public ObjectDescriptor(ColorTag color, ShapeTag shape, SizeTag size, CategoryTag category, float salience)
        {
            this.color = color;
            this.shape = shape;
            this.size = size;
            this.category = category;
            this.salience = salience;
        }

        public ObjectDescriptor Clone()
        {
            return new ObjectDescriptor(color, shape, size, category, salience);
        }

        /// <summary>Human-readable attribute value for the axis, used in the alien's spoken reasoning.</summary>
        public string DescribeAxis(GroundingGame.Knowledge.GeneralizationAxis axis)
        {
            switch (axis)
            {
                case Knowledge.GeneralizationAxis.Color: return color.ToString().ToLowerInvariant();
                case Knowledge.GeneralizationAxis.Shape: return shape.ToString().ToLowerInvariant();
                case Knowledge.GeneralizationAxis.Size: return size.ToString().ToLowerInvariant();
                case Knowledge.GeneralizationAxis.ObjectKind:
                    return shape.ToString().ToLowerInvariant() + "-shaped " + category.ToString().ToLowerInvariant();
                case Knowledge.GeneralizationAxis.Category: return category.ToString().ToLowerInvariant();
                default: return "this exact thing";
            }
        }
    }

    [Flags]
    public enum HazardTags
    {
        None = 0,
        Fragile = 1,
        Hazard = 2,
        Alive = 4
    }
}
