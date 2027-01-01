using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Burroughs.Formats;

namespace Burroughs.Field;

/// <summary>Un blocco sospeso della mappa 22 (map/all/MapYukaTable.tbb, tabella 1, 20 byte, 285 righe).</summary>
/// <param name="Stairs">Una scala (m022_blk02) invece di un appoggio (m022_blk01).</param>
/// <param name="Cells">I riquadri del pavimento da cui lo si vede: al più otto.</param>
public sealed record Isle(int Map, int Part, bool Stairs, Vector3 At, float Facing, int[] Cells)
{
    public static IEnumerable<Isle> ReadAll(TbcrFile floors)
    {
        for (int i = 0; floors.Tables.Count > 1 && i < floors.Tables[1].RowCount; i++)
        {
            var r = floors.Tables[1].Row(i).ToArray();
            if (r[0] == 0xFF) yield break;
            short S(int at) => BitConverter.ToInt16(r, at);
            yield return new(r[0], r[1], S(2) != 1, new Vector3(S(4), S(6), S(8)), S(0xA), r[0xC..0x14].Where(c => c != 0).Select(c => (int)c).ToArray());
        }
    }
}

public enum IsleState { Away, Coming, Rising, Standing, Sinking }

/// <summary>
/// I blocchi che nella mappa 22 fanno da pavimento (0x001E2C94, montati da 0x002F3FC4). Il suolo c'è sempre; loro no: spuntano quelli dei riquadri accanto a Flynn, più tardi se
/// sono lontani, e spariscono quando lui se ne va. I modelli sono pochi, nove appoggi e tre scale: chi non ne trova uno libero aspetta.
/// </summary>
public sealed class Isles
{
    public const int Footholds = 9, Stairways = 3, Rises = 0x265;
    private const int Moves = 15, Most = 64;
    private const float Near = 300, Slower = 0.01f;

    public sealed class Block
    {
        internal Block(Isle what) => What = what;
        public Isle What { get; }
        public IsleState State { get; internal set; }
        /// <summary>L'animazione del modello: 0 spunta, 1 sta, 2 sparisce.</summary>
        public int Clip { get; internal set; }
        internal bool Seen;
        internal int Time, Wait;
        /// <summary>Quale dei modelli della sua specie usa adesso; -1 nessuno.</summary>
        public int Model { get; internal set; } = -1;
    }

    private readonly Block[] _all;
    private bool _fresh = true;
    public IReadOnlyList<Block> All => _all;

    public Isles(IEnumerable<Isle> isles, int map, int part) => _all = isles.Where(i => i.Map == map && i.Part == part).Take(Most).Select(i => new Block(i)).ToArray();

    /// <summary>Si è entrati qui, in questo punto: quelli attorno ci sono già, senza spuntare e senza suono.</summary>
    public void Enter(int cell, Vector3 body)
    {
        foreach (var b in _all) { Turn(b, IsleState.Away, 0); b.Seen = false; }
        _fresh = true;
        Step(cell, body);
    }

    /// <summary>Un passo.</summary>
    /// <param name="cell">Il riquadro su cui si è, 0 se nessuno.</param>
    /// <returns>Quelli che cominciano a spuntare: si sentono.</returns>
    public IEnumerable<Block> Step(int cell, Vector3 body)
    {
        var rising = new List<Block>();
        foreach (var b in _all)
        {
            bool beside = cell != 0 && b.What.Cells.Contains(cell);
            switch (b.State)
            {
                case IsleState.Away when beside:
                    float far = Vector3.Distance(body, b.What.At);
                    if (_fresh || far < Near) { b.Seen = true; Turn(b, IsleState.Standing, 1); break; }
                    Turn(b, IsleState.Coming, b.Clip);
                    b.Wait = (int)(far * Slower);
                    break;
                case IsleState.Coming when ++b.Time >= b.Wait: b.Seen = true; Turn(b, IsleState.Rising, 0); rising.Add(b); break;
                case IsleState.Rising when ++b.Time > Moves: Turn(b, IsleState.Standing, 1); break;
                case IsleState.Standing when !beside: Turn(b, IsleState.Sinking, 2); break;
                case IsleState.Sinking when ++b.Time > Moves: b.Seen = false; Turn(b, IsleState.Away, 2); break;
            }
        }
        foreach (var b in _all) if (!b.Seen) b.Model = -1;
        foreach (var b in _all.Where(b => b.Seen && b.Model < 0))
            b.Model = Enumerable.Range(0, b.What.Stairs ? Stairways : Footholds).Except(_all.Where(o => o.What.Stairs == b.What.Stairs).Select(o => o.Model)).DefaultIfEmpty(-1).First();
        _fresh = false;
        return rising;
    }

    private static void Turn(Block b, IsleState to, int clip) => (b.State, b.Clip, b.Time) = (to, clip, 0);
}
