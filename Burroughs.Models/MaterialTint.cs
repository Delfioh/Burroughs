using System;
using System.Numerics;
using SPICA.Formats.CtrH3D.Model.Material;
using SPICA.PICA.Commands;

namespace Burroughs.Models;

/// <summary>
/// Che cosa fanno al colore i sei stadi del 3DS, ridotto a ciò che glTF sa dire: una tinta e i colori dei vertici.
/// Si eseguono gli stadi con la texture bianca e la luce piena: quello che esce è la tinta del materiale.
/// </summary>
internal readonly record struct MaterialTint(Vector4 Color, bool UsesVertexColor, bool Certain)
{
    public static MaterialTint Read(H3DMaterial material, bool hasVertexColor)
    {
        var p = material.MaterialParams;
        bool primary = false;
        var diffuse = p.DiffuseColor.ToVector4();
        var previous = Vector4.One;
        var buffer = p.TexEnvBufferColor.ToVector4();
        for (int i = 0; i < p.TexEnvStages.Length; i++)
        {
            var stage = p.TexEnvStages[i];
            var constant = StageShader.ConstantOf(p, i);
            Vector4 Source(PICATextureCombinerSource s)
            {
                switch (s)
                {
                    case PICATextureCombinerSource.PrimaryColor: primary = true; return hasVertexColor ? Vector4.One : diffuse;
                    case PICATextureCombinerSource.FragmentSecondaryColor: return new Vector4(0, 0, 0, 1);
                    case PICATextureCombinerSource.Constant: return constant;
                    case PICATextureCombinerSource.Previous: return previous;
                    case PICATextureCombinerSource.PreviousBuffer: return buffer;
                    default: return Vector4.One;
                }
            }

            var c = new Vector3[3];
            var a = new float[3];
            for (int k = 0; k < Arguments(stage.Combiner.Color); k++) c[k] = ColorOf(Source(stage.Source.Color[k]), stage.Operand.Color[k]);
            for (int k = 0; k < Arguments(stage.Combiner.Alpha); k++) a[k] = AlphaOf(Source(stage.Source.Alpha[k]), stage.Operand.Alpha[k]);
            var color = Combine(stage.Combiner.Color, c[0], c[1], c[2]) * (1 << (int)stage.Scale.Color);
            float alpha = Combine(stage.Combiner.Alpha, new Vector3(a[0]), new Vector3(a[1]), new Vector3(a[2])).X * (1 << (int)stage.Scale.Alpha);
            previous = Vector4.Clamp(new Vector4(color, alpha), Vector4.Zero, Vector4.One);
            // Il registro di appoggio prende l'uscita di questo stadio e la offre dal successivo.
            if (stage.UpdateColorBuffer) buffer = new Vector4(previous.X, previous.Y, previous.Z, buffer.W);
            if (stage.UpdateAlphaBuffer) buffer.W = previous.W;
        }

        // Nero o invisibile con tutto acceso: il colore arriva da un'animazione o da un calcolo che qui si perde.
        bool dark = MathF.Max(previous.X, MathF.Max(previous.Y, previous.Z)) < 0.02f, hidden = previous.W < 0.02f;
        if (dark) (previous.X, previous.Y, previous.Z) = (1, 1, 1);
        if (hidden) previous.W = 1;
        return new MaterialTint(previous, primary && hasVertexColor, !dark && !hidden);
    }

    private static int Arguments(PICATextureCombinerMode mode) => mode switch
    {
        PICATextureCombinerMode.Replace => 1,
        PICATextureCombinerMode.Interpolate or PICATextureCombinerMode.MultAdd or PICATextureCombinerMode.AddMult => 3,
        _ => 2,
    };

    private static Vector3 ColorOf(Vector4 v, PICATextureCombinerColorOp op)
    {
        var rgb = new Vector3(v.X, v.Y, v.Z);
        return op switch
        {
            PICATextureCombinerColorOp.Color => rgb,
            PICATextureCombinerColorOp.OneMinusColor => Vector3.One - rgb,
            PICATextureCombinerColorOp.Alpha => new Vector3(v.W),
            PICATextureCombinerColorOp.OneMinusAlpha => new Vector3(1 - v.W),
            PICATextureCombinerColorOp.Red => new Vector3(v.X),
            PICATextureCombinerColorOp.OneMinusRed => new Vector3(1 - v.X),
            PICATextureCombinerColorOp.Green => new Vector3(v.Y),
            PICATextureCombinerColorOp.OneMinusGreen => new Vector3(1 - v.Y),
            PICATextureCombinerColorOp.Blue => new Vector3(v.Z),
            _ => new Vector3(1 - v.Z),
        };
    }

    private static float AlphaOf(Vector4 v, PICATextureCombinerAlphaOp op) => op switch
    {
        PICATextureCombinerAlphaOp.Alpha => v.W, PICATextureCombinerAlphaOp.OneMinusAlpha => 1 - v.W,
        PICATextureCombinerAlphaOp.Red => v.X, PICATextureCombinerAlphaOp.OneMinusRed => 1 - v.X,
        PICATextureCombinerAlphaOp.Green => v.Y, PICATextureCombinerAlphaOp.OneMinusGreen => 1 - v.Y,
        PICATextureCombinerAlphaOp.Blue => v.Z, _ => 1 - v.Z,
    };

    private static Vector3 Combine(PICATextureCombinerMode mode, Vector3 a, Vector3 b, Vector3 c) => mode switch
    {
        PICATextureCombinerMode.Replace => a,
        PICATextureCombinerMode.Modulate => a * b,
        PICATextureCombinerMode.Add => a + b,
        PICATextureCombinerMode.AddSigned => a + b - new Vector3(0.5f),
        PICATextureCombinerMode.Interpolate => a * c + b * (Vector3.One - c),
        PICATextureCombinerMode.Subtract => a - b,
        PICATextureCombinerMode.MultAdd => a * b + c,
        PICATextureCombinerMode.AddMult => Vector3.Min(a + b, Vector3.One) * c,
        _ => Vector3.One, // prodotto scalare: dipende dalle normali
    };
}
