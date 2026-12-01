using System;
using System.Numerics;

namespace DreamGame.Core;

/// <summary>How a moving part moves what's built on it (see "Moving parts and controls" in docs/DESIGN.md).</summary>
public enum MotionKind
{
    /// <summary>Turns round its own X axis, through its middle: hinges.</summary>
    Swing,

    /// <summary>Pushes out along its own Y axis: pistons and rams (in stages), and a lift rail's carriage.</summary>
    Slide,

    /// <summary>Turns round its own Y axis: turntables.</summary>
    Spin,

    /// <summary>Pays cable out and reels it in: winches (the drum turns), and the pulley heads the cable runs over.</summary>
    Reel,
}

/// <summary>
/// A moving part's motion. Everything built on the part's moving face moves with it as one stiff section; the parts
/// of its model that move are on nodes (<see cref="Node"/> for the face that carries the section, "Stage1"... for a
/// ram's inner tubes, "Drum" and "Sheave" for the turning wheels), and <see cref="Pose"/> says where they are.
/// </summary>
public sealed class MotionSpec
{
    public MotionKind Kind;

    /// <summary>The travel's limits: degrees for swing and spin (both 0: turns all the way round), meters for slide and reel.</summary>
    public float Min, Max;

    /// <summary>Degrees or meters a second.</summary>
    public float Speed;

    /// <summary>The most it can move, in kilograms of what's built on it or hanging from it.</summary>
    public float LoadKg;

    /// <summary>A ram's inner tubes between the barrel and the rod: each slides out its share of the stroke.</summary>
    public int Stages;

    /// <summary>A drum's or sheave's radius (m), for how far it turns as cable runs over it.</summary>
    public float DrumRadius;

    /// <summary>The model node that carries the moving section.</summary>
    public const string Node = "Moving";

    /// <summary>Whether it turns all the way round, with no limits.</summary>
    public bool Endless => Kind == MotionKind.Spin && Min == 0 && Max == 0;

    /// <summary>
    /// Where one of the model's nodes is at a travel (degrees or meters), as a transform in the node's own frame (applied
    /// before the node is placed). Nodes that don't move stay where they are.
    /// </summary>
    public Matrix4x4 Pose(string node, float travel)
    {
        switch (Kind)
        {
            case MotionKind.Swing when node == Node:
                return Matrix4x4.CreateRotationX(travel * MathF.PI / 180f);
            case MotionKind.Spin when node == Node:
                return Matrix4x4.CreateRotationY(travel * MathF.PI / 180f);
            case MotionKind.Slide when node == Node:
                return Matrix4x4.CreateTranslation(0, travel, 0);
            case MotionKind.Slide when node.StartsWith("Stage") && int.TryParse(node.AsSpan(5), out int i):
                // Each tube slides out its share: the first a part, the next two parts, the rod all of it.
                return Matrix4x4.CreateTranslation(0, travel * i / (Stages + 1f), 0);
            case MotionKind.Reel when node is "Drum" or "Sheave" && DrumRadius > 0:
                return Matrix4x4.CreateRotationX(-travel / DrumRadius);
            default:
                return Matrix4x4.Identity;
        }
    }
}
