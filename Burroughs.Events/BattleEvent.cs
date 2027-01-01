using System;
using System.Collections.Generic;
using System.Buffers.Binary;
using System.Text;
using Burroughs.Formats;

namespace Burroughs.Events;

/// <summary>Quando una battaglia della storia chiama il suo script.</summary>
/// <remarks>
/// Li smista 0x0027E668. Il 3 e il 7 (prima di un'azione, prima di una fuga di un nemico) non li usa nessuno script. <c>AfterAction</c> può valere per un demone solo,
/// come <c>Fallen</c>: allora conta chi ha agito. <c>Prelude</c> viene prima di tutto, coi nemici che non sono ancora arrivati (0x00334C58).
/// </remarks>
public enum BattleMoment { Start = 0, OurTurn = 1, TheirTurn = 2, AfterAction = 4, Fallen = 5, Fled = 6, Won = 8, Prelude = 9 }

/// <summary>Una riga di ProTable_BtlEventNNN.tbb (36 byte): in che momento, quale procedura. Altri momenti esistono, qui restano numeri.</summary>
/// <param name="Demon">Solo per lui: il nemico che cade.</param>
public sealed record BattleHook(BattleMoment When, string Procedure, int? Demon = null)
{
    public static IEnumerable<BattleHook> ReadAll(TbcrFile file)
    {
        var rows = file.Tables[0];
        for (int i = 0; i < rows.RowCount; i++)
        {
            var r = rows.Row(i);
            string name = Encoding.ASCII.GetString(r.Slice(4, r.Length - 4)).Split('\0')[0];
            if (name.Length > 0) yield return new((BattleMoment)r[0], name, r[1] != 0 && BinaryPrimitives.ReadUInt16LittleEndian(r[2..]) is > 0 and var demon ? demon : null);
        }
    }
}

/// <summary>La morte in 3D di un boss, vista dallo script che la chiede: vedi <see cref="BossDying"/>.</summary>
public interface IDeathbed
{
    /// <summary>La fa cominciare, se non è già cominciata. Vero quando lo script può andare avanti.</summary>
    bool Dies(int demon, int boss);
    /// <summary>Non deve più aspettare: finisce il giro e si spezza.</summary>
    void Lets();
    bool Over { get; }
}

/// <summary>
/// Chi combatte, visto dagli script della storia. I posti sono quelli di <see cref="BattleCues.SeatOf"/>; <see cref="Flynn"/> e <see cref="Ours"/> stanno per lui
/// e per tutta la squadra in campo.
/// </summary>
public interface IArena
{
    const int Flynn = -1, Ours = -2;
    ParleyHero Hero { get; }
    int Hp(int seat);
    /// <summary>Quante volte è stato colpito, senza debolezze né critici.</summary>
    int Struck(int seat);
    /// <summary>I PV non scendono mai sotto uno.</summary>
    void Lose(int hp, int mp);
    /// <summary>Lo stesso a tutta la squadra, contando per ognuno quanto.</summary>
    void Drain(Func<ParleyHero, (int Hp, int Mp)> much);
    /// <param name="cures">Passano anche veleno, panico, sonno, blocco e malattia (0x002F1330, maschera 0x3E0).</param>
    void Heal(int hpPercent, int mpPercent, bool cures);
    void Boost(int seat, int which, int by);
    /// <summary>L'effetto di un potenziamento su chi lo riceve: <c>commonUp</c> se sale, <c>commonDw</c> se scende (0x0030B840).</summary>
    void Glows(int seat, bool up);
    /// <param name="fair">Chi resiste può scamparla.</param>
    void Ail(int seat, int ailment, bool on, bool fair);
    /// <summary>Un nemico che non può cadere: gli resta un PV, e a chiudere ci pensa lo script.</summary>
    void Spare(int demon);
    /// <summary>Se ne va, senza che nessuno l'abbia battuto: chi sta a quel posto, che lo script si è fatto dire prima (0x22E), non quel demone.</summary>
    void Leaves(int seat);
}

/// <summary>
/// Ciò che gli script di una battaglia chiedono e comandano in più (battle/event/BtlEventNNN): il turno, le icone, la salute dei nemici, i
/// segni che si lasciano da una chiamata all'altra, il demone che si fa avanti a parlare.
/// </summary>
public sealed class BattleCues
{
    /// <summary>
    /// Passi per scurire la scena (misurati), per nascondere o mostrare i nemici (20, 0x00312794), e per chi parla: ne aspetta tre, compare in
    /// otto e se ne va in quattro (gli otto stanno nel moto 0 di moti.bin, e si vedono in Pocky su e124_01 ed e663_06; lo mette 0x00295798, in battaglia come nelle scene).
    /// </summary>
    public const int Dims = 7, Hides = 20, Entry = 23, Waits = 3, Shows = 8, Leaves = 4;
    private int _here;
    private ulong _marks;

    /// <summary>Uno dei compagni entra in battaglia adesso.</summary>
    public Action? Joins { get; set; }
    /// <summary>Via il segno da chi sta agendo.</summary>
    public Action? Unmarks { get; set; }
    /// <summary>Il turno, da uno.</summary>
    public Func<int> Turn { get; set; } = () => 1;
    /// <summary>Quante icone restano, intere o lampeggianti.</summary>
    public Func<int> Icons { get; set; } = () => 0;
    /// <summary>I punti vita e il massimo di chi è ancora in piedi con quel numero; niente se non c'è.</summary>
    public Func<int, (int Hp, int Most)?> Health { get; set; } = _ => null;

    /// <summary>Le altre domande sulla battaglia, quelle che fa anche chi muove i nemici (`EnemyMind.Answer`); niente se il comando non è una domanda.</summary>
    public Func<int, Func<int, int>, int?> Asks { get; set; } = (_, _) => null;

    /// <summary>Il numero del posto di un nemico; -1 se non c'è.</summary>
    public Func<int, int> SeatOf { get; set; } = _ => -1;
    public IArena? Arena { get; set; }
    public IDeathbed? Deathbed { get; set; }
    /// <summary>La striscia e le icone del turno si vedono. I ritratti ci sono sempre (visto in Pocky col Minotaur).</summary>
    public bool Panels { get; private set; } = true;
    /// <summary>Che cosa succede quando un nemico che non può cadere arriva in fondo.</summary>
    public (int Demon, string Procedure)? AtTheEnd { get; private set; }
    /// <summary>Chi se n'è già andato a quel modo: succede una volta sola.</summary>
    public string? TakeTheEnd() { var said = AtTheEnd?.Procedure; AtTheEnd = null; return said; }
    /// <summary>Icone regalate a chi sta giocando, lampeggianti; o tolte, se il numero è negativo.</summary>
    public Action<int>? Grants { get; set; }
    /// <summary>Un effetto che si apre in mezzo alla scena.</summary>
    public Action<string>? Bursts { get; set; }

    /// <summary>La scena si apre (24F): si guarda da davanti, non dal lato di chi tocca.</summary>
    public Action? Fronts { get; set; }
    /// <summary>I nemici rinunciano: chi sta agendo passa e se ne vanno tutte le loro icone (costo 15 di 0x0026C120). Si legge una volta sola.</summary>
    public bool TakeRefusal() { bool said = _refuses; _refuses = false; return said; }
    /// <summary>Lo script ha chiuso la battaglia: né vinta né persa, si torna alla storia.</summary>
    public bool Closed { get; private set; }
    /// <summary>Il velo sopra la scena: di che colore, e quanto copre.</summary>
    public (byte R, byte G, byte B) VeilTint { get; private set; }
    public float Veil { get; private set; }
    private float _veilTo, _veilBy;
    private bool _refuses, _blinks;
    private string? _burst;

    /// <summary>Un demone fa il suo verso: chi, e di quale gruppo (vedi DemonVoices).</summary>
    public Action<int, int>? Cry { get; set; }
    /// <summary>L'Orda in campo, e che cosa dice in ogni occasione (<see cref="HordeTalk"/>).</summary>
    public int Horde { get; set; }
    /// <summary>La barriera che protegge i nemici si alza o cade.</summary>
    public Action<bool>? Wards { get; set; }
    /// <summary>Il turno in corso ricomincia, con tutte le sue icone.</summary>
    public Action? Renews { get; set; }
    /// <summary>Quanti dell'Orda restano, in centesimi: meno sono, meno voci ha il coro.</summary>
    public Func<int>? Standing { get; set; }
    public HordeTalk? Words { get; set; }
    /// <summary>Chi si fa sentire all'inizio di un incontro della storia; 0 se hanno cominciato i nemici, che hanno già parlato.</summary>
    public int Herald { get; set; }
    /// <summary>Il demone che sta crescendo, per gli script dei risultati.</summary>
    public int Grown { get; set; }

    /// <summary>Il demone che parla da vicino.</summary>
    public int? Speaker { get; private set; }
    public float SpeakerAlpha { get; private set; }
    /// <summary>Se ne sta andando.</summary>
    public bool SpeakerLeaves => _leaves;
    /// <summary>Quanto è scurita la scena, da 0 a 1, e quanto si vedono i nemici.</summary>
    public float Dim { get; private set; }
    public float Enemies { get; private set; } = 1;
    private bool _dim, _hidden, _leaves;
    /// <summary>I nemici escono dal vortice come all'apertura, solo quando lo dice lo script; restituisce quanti passi dopo il primo comincia l'ultimo.</summary>
    public Func<int>? Enters { get; set; }
    private int _came, _queue;

    /// <summary>Qualcuno si fa avanti senza che lo chieda uno script, o se ne va: il nuovo nato di una fusione.</summary>
    public void Comes(int? demon)
    {
        if (demon == null) { _leaves = Speaker != null; return; }
        (Speaker, SpeakerAlpha, _here, _leaves) = (demon, 0, 0, false);
    }

    /// <summary>Al posto di chi sta davanti ce n'è già un altro, senza dissolvenza: una trasformazione.</summary>
    public void Becomes(int demon) { if (Speaker != null) Speaker = demon; }

    /// <summary>Finito lo script la battaglia riprende, e la striscia del turno torna da sola.</summary>
    public void Resume() => Panels = true;

    /// <summary>Comincia un'altra battaglia.</summary>
    /// <param name="absent">I nemici non ci sono ancora: li fa entrare lo script.</param>
    public void Forget(bool absent = false)
    {
        (_marks, Speaker, SpeakerAlpha, Dim, Enemies, _dim, _hidden, _leaves) = (0, null, 0, 0, absent ? 0 : 1, false, absent, false);
        (_blinks, Closed, _refuses, _burst, Veil, _veilTo, Panels, AtTheEnd) = (false, false, false, null, 0, 0, true, null);
    }

    public void Tick()
    {
        Dim = Math.Clamp(Dim + (_dim ? 1f : -1f) / Dims, 0, 1);
        if (Veil != _veilTo) Veil = _veilBy <= 0 ? _veilTo : Veil < _veilTo ? Math.Min(_veilTo, Veil + _veilBy) : Math.Max(_veilTo, Veil - _veilBy);
        if (_blinks && Veil == _veilTo) (_veilTo, _blinks) = (0, false);
        _came++;
        Enemies = Math.Clamp(Enemies + (_hidden ? -1f : 1f) / Hides, 0, 1);
        if (_leaves) SpeakerAlpha = Math.Max(0, SpeakerAlpha - 1f / Leaves);
        else if (Speaker != null) SpeakerAlpha = Math.Clamp((++_here - Waits) / (float)Shows, 0, 1);
        if (_leaves && SpeakerAlpha == 0) (Speaker, _leaves) = (null, false);
    }

    private static readonly (byte, byte, byte)[] Tints =
        { (0, 0, 0), (255, 255, 255), (0, 0, 0), (0xA1, 0x1D, 0x07), (0x91, 0x10, 0x41), (0xFC, 0xFE, 0x04), (0xFC, 0xFE, 0x22), (0x54, 0xFC, 0xE8) };

    private void Boost(int seat, int which, int by)
    {
        for (int i = 0; i < 3; i++) if (which == i || which == 3) Arena?.Boost(seat, i, by);
        if (by != 0) Arena?.Glows(seat, by > 0);
    }

    /// <summary>Quanto toglie: una percentuale del massimo, di quanto si ha, o proprio quel numero (0x003005B8).</summary>
    private static int Part(int much, int of, int now, int most) => of switch { 0 => most * much / 100, 1 => now * much / 100, 2 => much, _ => 0 };

    /// <summary>Un lampo di quel velo: tanti passi per salire e altrettanti per andarsene (comando 11 di 0x00345194).</summary>
    public void Blink(int steps, float covers)
    {
        VeilTint = (255, 255, 255);
        (_veilTo, _veilBy, _blinks) = (covers, covers / steps, true);
    }

    private bool Cover(int steps, float to)
    {
        if (Veil == to) return true;
        if (_veilTo != to || _veilBy == 0) (_veilTo, _veilBy) = (to, steps <= 0 ? 1 : Math.Max(Math.Abs(to - Veil), 0.001f) / steps);
        return false;
    }

    /// <returns>Come <see cref="ICommands.Run"/>, o niente se il comando non è di quelli.</returns>
    internal bool? Run(int command, Script s)
    {
        switch (command)
        {
            case 0x146: (Speaker, SpeakerAlpha, _here, _leaves) = (s.Int(0), 0, 0, false); return true; // 0x002FFFEC
            case 0x147: _leaves = true; return true; // 0x0030B5D8
            case 0x195: s.Answer(Turn() >= s.Int(0) ? 1 : 0); return true; // 0x002F0FA4
            case 0x1A5: s.Answer(Health(s.Int(0)) is { } h && h.Hp * 100 / Math.Max(1, h.Most) <= s.Int(1) ? 1 : 0); return true; // 0x002F03D0
            case 0x1FE: s.Answer(Icons()); return true; // 0x002E3EB4
            case 0x21A: s.Answer((_marks >> s.Int(0) & 1) != 0 ? 1 : 0); return true; // 0x002F78A0
            case 0x21B: _marks |= 1ul << s.Int(0); return true; // 0x002F123C
            case 0x21C: _marks &= ~(1ul << s.Int(0)); return true; // 0x002F78E8
            case 0x102: s.Answer(Arena?.Hero.Hp ?? 1); return true; // 0x002DC004: a Flynn caduto nessuno rivolge la parola
            case 0x103: if (Arena is { } hurt) hurt.Lose(Math.Min(s.Int(0), hurt.Hero.Hp - 1), 0); return true; // 0x002F7948
            case 0x104: s.Answer(Arena?.Hero.Mp ?? 0); return true;
            case 0x106: Arena?.Lose(0, s.Int(0)); return true;
            case 0x21D or 0x21E: Panels = command == 0x21E; return true; // 0x00267F68, 0x0026CA8C
            case 0x220: Arena?.Ail(IArena.Flynn, s.Int(0), s.Int(1) != 0, s.Int(2) != 0); return true; // 0x00300374
            case 0x221: Arena?.Ail(IArena.Ours, s.Int(0), s.Int(1) != 0, s.Int(2) != 0); return true; // 0x0030B9A0
            case 0x223: Boost(IArena.Flynn, s.Int(0), s.Int(1)); return true; // 0x0030B840
            case 0x224: Boost(IArena.Ours, s.Int(0), s.Int(1)); return true; // 0x003128C8
            case 0x225: Boost(s.Int(0), s.Int(1), s.Int(2)); return true; // 0x00312634
            case 0x227: Arena?.Drain(f => (Part(s.Int(0), s.Int(1), f.Hp, f.MostHp), 0)); return true; // 0x00300538
            case 0x228: Arena?.Drain(f => (0, Part(s.Int(0), s.Int(1), f.Mp, f.MostMp))); return true; // 0x00300710
            case 0x229: Arena?.Heal(s.Int(0), s.Int(1), s.Int(2) > 0); return true; // 0x002F12EC
            case 0x22C: s.Answer(Arena?.Hp(s.Int(0)) ?? 0); return true; // 0x002E4058
            case 0x239: Arena?.Spare(s.Int(0)); return true; // 0x0030BB90
            case 0x23C: s.Answer(Arena?.Struck(s.Int(0)) ?? 0); return true; // 0x0031872C, contate a 0x003CDEC4
            case 0x27D: AtTheEnd = (s.Int(0), s.Text(1)); return true; // 0x003237C8
            case 0x139: Arena?.Leaves(s.Int(0)); return true; // 0x00300310
            case 0x252: if (Herald > 0) Cry?.Invoke(Herald, DemonVoices.Glad); return true; // 0x00312B8C
            case 0x255: Cry?.Invoke(s.Int(0), s.Int(1)); return true; // 0x0030BB60
            case 0x25C: s.Answer(Horde); return true; // 0x002F12A8
            case 0x25A: s.Answer(Words?.Line(s.Int(0), s.Int(1)) ?? -1); return true; // 0x00312854
            case 0x271: s.Answer(Grown); return true; // il nuovo nato di una fusione: chi è lo si vede in Pocky, la funzione non è stata letta
            case 0x070: s.Answer(Grown); return true; // 0x00324738: chi è salito di livello
            case 0x072 or 0x280 or 0x281: s.Answer(0); return true; // 0x003247B0, 0x00328EC4, 0x00328700: l'abilità di cui si parla; il suo nome da noi lo mette chi racconta (Ripening.Fill)
            // Il primo piano di chi sta parlando che rientra, il fondale preparato prima: da noi non c'è niente da fare.
            case 0x261: Unmarks?.Invoke(); return true; // 0x003253D8
            case 0x256: return true; // 0x002F10DC
            case 0x245: Wards?.Invoke(s.Int(0) > 0); return true; // 0x0031CC6C, letto a 0x003CD430
            case 0x25D: Renews?.Invoke(); return true; // 0x00327D24
            case 0x257: return true; // 0x002DBF80: a che brano tornare quando un altro finisce
            case 0x21F: Grants?.Invoke(s.Int(0)); return true; // 0x0031F434, 0x0026C120: da -4 a 4
            case 0x22E: s.Answer(SeatOf(s.Int(0))); return true; // 0x0031CD48
            case 0x231: Closed = true; return true; // 0x002CFBA4: con 1 l'esito e' 11, che paga i premi, con 0 e' 12, che non li paga (0x001FD79C). Gli script del gioco usano solo 0
            case 0x240: return true; // 0x00338424: prepara i disegni di un demone
            case 0x241: // 0x00336E20: i nemici entrano, con gli stessi numeri dell'apertura (0x00439A20)
                (_hidden, _came) = (false, 0);
                if (Enters != null) (_queue, Enemies) = (Enters(), 1);
                return true;
            case 0x242: return Enters == null ? Enemies >= 1 : _came >= Entry + _queue; // 0x003369F8; misurato in Pocky: 23 passi con uno, 35 con quattro
            case 0x243: _refuses = true; return true; // 0x00323590, 0x003D35AC
            case 0x246: return Cover(s.Int(0), 0); // 0x003125A4
            case 0x247: // 0x00318658, 0x0024511C: passi, colore, quanto copre su 255. I colori sono in 0x00439A3C
                VeilTint = (uint)s.Int(1) < (uint)Tints.Length ? Tints[s.Int(1)] : default;
                return Cover(s.Int(0), s.Int(2) / 255f);
            case 0x249: return Deathbed?.Dies(s.Int(1), s.Int(0)) ?? true; // 0x002FFE9C: comincia la morte in 3D di un boss, e aspetta che sia ben avviata
            case 0x24A: Deathbed?.Lets(); return true; // 0x002FFF04
            case 0x24B: return Deathbed?.Over ?? true; // 0x002F1160
            case 0x24C: _burst = s.Text(0); return true; // 0x003DB484: carica l'effetto
            case 0x24D: return true;
            case 0x24E: if (_burst != null) Bursts?.Invoke(_burst); return true; // 0x002CFBFC
            case 0x236: _dim = s.Int(0) != 0; return _dim ? Dim >= 1 : Dim <= 0; // 0x002F11C4: aspetta che abbia finito
            case 0x238: _hidden = s.Int(0) == 0; return true; // 0x00312794
            case 0x254: Joins?.Invoke(); return true; // 0x002FFF20
            case 0x24F: Fronts?.Invoke(); return true; // 0x002E4008: la scena si apre davvero, e la telecamera torna di fronte (0x003C7988); cambia anche i pulsanti dello schermo di sotto (0x002B8B78)
            default:
                if (Asks(command, s.Int) is not { } answer) return null;
                s.Answer(answer);
                return true;
        }
    }
}
