using System;
using System.Collections.Generic;
using Godot;

namespace Burroughs.Viewer;

/// <summary>
/// Le quinte: ciò che riempie i lati quando lo schermo è più largo di 16:9 e l'illustrazione finisce. È roba nostra, nel gioco non c'è: sul 3DS lo schermo è largo 400 e basta.
/// Le illustrazioni sono file larghi 512, ma il disegno vero va dalla colonna 37 alla 475: il resto lo aggiungeva il gioco per il 3D, ricopiando i bordi alla buona.
/// Quindi 438 punti: bastano al 16:9 (427), non a un telefono 20:9 (533). Dietro c'è la stessa illustrazione, sfocata e in ombra; davanti una filettatura.
/// </summary>
public sealed class Wings
{
    /// <summary>Dove comincia e dove finisce il disegno vero, in colonne del file.</summary>
    public const int First = 37, Last = 475;
    /// <summary>Quanto sporge per parte dallo schermo del 3DS, che del file mostra le colonne da 56 a 456.</summary>
    public const int Juts = 56 - First;
    private static readonly Color Gold = new(0xe0b45cff), Night = new(0x0b0d14ff);
    private readonly Dictionary<Texture2D, Texture2D> _mist = new();

    /// <summary>Se c'è posto per le quinte: sotto i due punti per parte non si vedrebbero, e in 16:9 non servono.</summary>
    public static bool Fit(Vector2 size, float zoom, float juts = Juts) => (size.X / zoom - 400) / 2 - juts > 2;

    /// <param name="left">Dove comincia lo schermo del 3DS nella finestra, in punti veri.</param>
    /// <param name="picture">L'illustrazione da cui prendere i colori; senza, resta il buio.</param>
    /// <param name="over">Di quanto è spostata a destra la scena, in punti del 3DS.</param>
    public void Draw(CanvasItem on, Vector2 size, float zoom, float left, Texture2D picture, float alpha, float over = 0)
    {
        if (alpha > 0 && Fit(size, zoom)) Pair(on, size, zoom, left + (over - Juts) * zoom, left + (over + 400 + Juts) * zoom, Mist(picture), alpha);
    }

    /// <summary>Attorno a ciò che si muove, un filmato o il quadro del titolo: i colori arrivano già sfocati da <see cref="LiveMist"/>.</summary>
    /// <param name="juts">Quanto l'immagine sporge dai 400 punti del 3DS, per parte.</param>
    public static void Around(CanvasItem on, Vector2 size, Texture2D mist, float juts)
    {
        float zoom = size.Y / 240, left = (size.X - 400 * zoom) / 2;
        if (Fit(size, zoom, juts)) Pair(on, size, zoom, left - juts * zoom, left + (400 + juts) * zoom, mist, 1);
    }

    private static void Pair(CanvasItem on, Vector2 size, float zoom, float begins, float ends, Texture2D mist, float alpha)
    {
        if (begins > 2 * zoom) Wing(on, begins, 0, size.Y, zoom, mist, alpha, false);
        if (size.X - ends > 2 * zoom) Wing(on, ends, size.X, size.Y, zoom, mist, alpha, true);
    }

    /// <param name="edge">Il bordo verso l'illustrazione.</param>
    /// <param name="rim">Il bordo dello schermo.</param>
    private static void Wing(CanvasItem on, float edge, float rim, float high, float zoom, Texture2D mist, float alpha, bool right)
    {
        float way = right ? 1 : -1, wide = Math.Abs(rim - edge);
        var plate = new[] { new Vector2(edge, 0), new Vector2(rim, 0), new Vector2(rim, high), new Vector2(edge, high) };
        on.DrawColoredPolygon(plate, Night with { A = alpha });
        if (mist != null)
        {
            // Riflessa: sul filo i colori sono quelli del bordo, e verso fuori si torna indietro nel quadro facendo buio.
            Color near = new(0.62f, 0.62f, 0.66f, alpha), far = new(0.2f, 0.2f, 0.24f, alpha);
            float from = right ? 1 : 0, to = right ? 0.62f : 0.38f;
            on.DrawPolygon(plate, new[] { near, far, far, near }, new[] { new Vector2(from, 0), new Vector2(to, 0), new Vector2(to, 1), new Vector2(from, 1) }, mist);
        }
        // La trama: rombi incastrati, appena più chiari, che si perdono verso il bordo dello schermo.
        float cell = 12 * zoom, tall = cell * 1.7f;
        for (float x = cell * 0.9f; x - cell / 2 < wide; x += cell)
            for (float y = high / 2 - MathF.Ceiling(high / 2 / tall) * tall; y < high + tall; y += tall)
            {
                float shine = alpha * 0.2f * (1 - 0.75f * Math.Clamp(x / wide, 0, 1)) * (1 - MathF.Pow(Math.Abs(y - high / 2) / (high / 2 + tall), 2));
                Lozenge(on, new Vector2(edge + way * x, y), cell / 2, tall / 2, Gold with { A = shine }, zoom * 0.5f);
                Lozenge(on, new Vector2(edge + way * x, y), cell / 5, tall / 5, Gold with { A = shine * 0.8f }, zoom * 0.5f);
            }
        // Ombra sull'illustrazione e filettatura, piena a metà altezza e spenta in cima e in fondo.
        Fade(on, edge, edge - way * 9 * zoom, high, Colors.Black with { A = 0.5f * alpha });
        Fade(on, edge, edge + way * 5 * zoom, high, Colors.Black with { A = 0.55f * alpha });
        Thread(on, edge, high, 1.1f * zoom, Gold with { A = alpha });
        Thread(on, edge + way * 3.2f * zoom, high, 0.5f * zoom, Gold with { A = 0.55f * alpha });
        foreach (var (y, much) in new[] { (0.5f, 1f), (0.26f, 0.55f), (0.74f, 0.55f) })
        {
            var at = new Vector2(edge, high * y);
            Gem(on, at, 5 * much * zoom, 9 * much * zoom, Night with { A = alpha });
            Lozenge(on, at, 5 * much * zoom, 9 * much * zoom, Gold with { A = alpha * (0.5f + much / 2) }, 0.8f * zoom);
            Gem(on, at, 2 * much * zoom, 3.6f * much * zoom, Gold with { A = alpha * (0.5f + much / 2) });
        }
    }

    private static Vector2[] Points(Vector2 at, float wide, float high) => new[] { at + new Vector2(0, -high), at + new Vector2(wide, 0), at + new Vector2(0, high), at + new Vector2(-wide, 0) };
    private static void Gem(CanvasItem on, Vector2 at, float wide, float high, Color color) => on.DrawColoredPolygon(Points(at, wide, high), color);
    private static void Lozenge(CanvasItem on, Vector2 at, float wide, float high, Color color, float thick)
    {
        if (color.A < 0.004f) return;
        var p = Points(at, wide, high);
        on.DrawPolyline(new[] { p[0], p[1], p[2], p[3], p[0] }, color, thick, true);
    }

    /// <summary>Una fascia verticale piena in <paramref name="from"/> e trasparente in <paramref name="to"/>.</summary>
    private static void Fade(CanvasItem on, float from, float to, float high, Color color)
    {
        var clear = color with { A = 0 };
        on.DrawPolygon(new[] { new Vector2(from, 0), new Vector2(to, 0), new Vector2(to, high), new Vector2(from, high) }, new[] { color, clear, clear, color });
    }

    private static void Thread(CanvasItem on, float x, float high, float thick, Color color)
    {
        var dim = color with { A = color.A * 0.12f };
        float a = x - thick / 2, b = x + thick / 2;
        on.DrawPolygon(new[] { new Vector2(a, 0), new Vector2(b, 0), new Vector2(b, high / 2), new Vector2(a, high / 2) }, new[] { dim, dim, color, color });
        on.DrawPolygon(new[] { new Vector2(a, high / 2), new Vector2(b, high / 2), new Vector2(b, high), new Vector2(a, high) }, new[] { color, color, dim, dim });
    }

    /// <summary>L'illustrazione sfocata: rimpicciolita fino a restarne le macchie, e riallargata.</summary>
    private Texture2D Mist(Texture2D picture)
    {
        if (picture == null || _mist.TryGetValue(picture, out var known)) return picture == null ? null : _mist[picture];
        if (picture.GetImage() is not { } image || image.IsEmpty()) return _mist[picture] = null;
        if (image.IsCompressed()) image.Decompress();
        image.Convert(Image.Format.Rgb8);
        int wide = image.GetWidth(), high = image.GetHeight();
        var art = wide == 512 && high == 256 ? image.GetRegion(new Rect2I(First, 8, Last - First, 240)) : image;
        art.Resize(20, 10, Image.Interpolation.Lanczos);
        // Una scritta sul nero (gli avvisi prima del prologo) sfocata lascia solo degli aloni: lì sta meglio il buio.
        float light = 0;
        for (int i = 0; i < 200; i++) light += art.GetPixel(i % 20, i / 20).Luminance;
        if (light / 200 < 0.06f) return _mist[picture] = null;
        art.Resize(480, 240, Image.Interpolation.Cubic); // le texture qui non si sfumano da sole
        return _mist[picture] = ImageTexture.CreateFromImage(art);
    }
}

/// <summary>Un'immagine che si muove, sfocata a ogni fotogramma per <see cref="Wings"/>: ridisegnata in quarantotto punti per ventiquattro, ognuno la media di ciò che ha attorno.</summary>
public partial class LiveMist : SubViewport
{
    private readonly ColorRect _sheet;
    private static readonly Shader Blur = new() { Code = """
        shader_type canvas_item;
        uniform sampler2D source : filter_linear, repeat_disable;
        uniform vec4 region = vec4(0.0, 0.0, 1.0, 1.0);
        void fragment() {
            vec3 sum = vec3(0.0);
            for (int y = -3; y <= 3; y++) for (int x = -3; x <= 3; x++)
                sum += texture(source, region.xy + region.zw * clamp(UV + vec2(float(x), float(y)) * vec2(0.03, 0.045), vec2(0.01), vec2(0.99))).rgb;
            COLOR = vec4(sum / 49.0, 1.0);
        }
        """ };

    public LiveMist()
    {
        (Size, Disable3D, RenderTargetUpdateMode) = (new Vector2I(48, 24), true, UpdateMode.Always);
        AddChild(_sheet = new ColorRect { Size = new Vector2(48, 24), Material = new ShaderMaterial { Shader = Blur } });
    }

    /// <param name="region">Quale parte dell'immagine, da 0 a 1.</param>
    public void Take(Texture2D source, Rect2? region = null)
    {
        var sheet = (ShaderMaterial)_sheet.Material;
        sheet.SetShaderParameter("source", source);
        var part = region ?? new Rect2(0, 0, 1, 1);
        sheet.SetShaderParameter("region", new Vector4(part.Position.X, part.Position.Y, part.Size.X, part.Size.Y));
    }
}
