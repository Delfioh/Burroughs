using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using Burroughs.Formats;
using Burroughs.Play;

namespace Burroughs.Viewer;

/// <summary>
/// Musica, effetti e voci, dai file che la sonda ha messo in uscita/suoni. I numeri sono quelli del gioco: 0x01000026 è il suono 0x26.
/// Il volume dell'archivio (0-127) è preso in proporzione: come lo pieghi il processore sonoro non è stato letto.
/// Se un file manca, silenzio: il gioco deve andare avanti lo stesso.
/// </summary>
public partial class Sounds : Node
{
    private const float Tick = 1 / 30f;
    /// <summary>In quanti passi il gioco ferma la musica all'inizio di una battaglia (0x001FCA2C), e in quanti la riprende dopo (0x00287590).</summary>
    public const int Pauses = 30, Returns = 60;
    private static Sounds _shared;
    private readonly string _folder;
    private readonly Dictionary<int, (int Volume, string File)> _list = new();
    private readonly HashSet<int> _ambient = new();
    private readonly Dictionary<string, AudioStreamWav> _loaded = new();
    private readonly List<(float Left, float Right, float Loud)> _sides = new();
    private readonly List<string> _spoken = new();
    private AudioStreamPlayer _music = new(), _voice;
    private int _playing;
    /// <summary>Quanto di ogni file passa anche dalle uscite di riserva.</summary>
    private readonly Dictionary<string, int> _sent = new();

    /// <summary>La musica fermata a metà, che può riprendere da lì.</summary>
    private (int Number, AudioStreamPlayer Player) _held;

    public Sounds() { }
    public Sounds(string folder)
    {
        _folder = folder;
        string list = Path.Combine(folder, "elenco.txt"), sides = Path.Combine(folder, "voice_pan.tbl");
        if (GameFiles.Exists(list))
            foreach (string line in File.ReadLines(list))
                if (line.Split('\t') is { Length: >= 3 } p)
                {
                    int number = Convert.ToInt32(p[0], 16);
                    _list[number] = (int.Parse(p[1]), p[2]);
                    if (p.Length > 4) _sent[p[2]] = int.Parse(p[4]);
                    if (p.Length > 3 && p[3].StartsWith("STRM_ENV")) _ambient.Add(number);
                }
        if (!GameFiles.Exists(sides)) return;
        // 12 byte a voce: nome, lato (0 sinistra, 1 destra, 2 in mezzo), volume. Le proporzioni stanno in 0x002F4EDC.
        byte[] t = GameFiles.ReadAllBytes(sides);
        for (int i = 0; i + 12 <= t.Length; i += 12)
        {
            float loud = Volumes.Gain(t[i + 10]), near = 0.707f, far = t[i + 8] >= 2 ? 0.707f : 0.1f;
            _sides.Add(t[i + 8] == 1 ? (far, near, loud) : (near, far, loud));
            _spoken.Add(System.Text.Encoding.ASCII.GetString(t, i, 8).TrimEnd('\0'));
        }
    }

    public override void _Ready()
    {
        AddChild(_music);
        if (_music.Stream != null) _music.Play();
    }

    /// <summary>
    /// I suoni di tutta la partita: stanno alla radice, così la musica passa da una scena all'altra come nel gioco, e quella della mappa
    /// aspetta la fine della battaglia.
    /// </summary>
    public static Sounds Of(Node who, string folder)
    {
        if (IsInstanceValid(_shared)) return _shared;
        _shared = new Sounds(folder);
        who.GetTree().Root.CallDeferred(Node.MethodName.AddChild, _shared);
        return _shared;
    }

    /// <summary>I volumi di adesso.</summary>
    public static Volumes Levels { get; private set; } = Volumes.First;

    /// <summary>La musica che va, e quella fermata, cambiano subito (0x0025A004); gli effetti e le voci da quelli dopo.</summary>
    public static void Tune(Volumes to)
    {
        Levels = to;
        if (!IsInstanceValid(_shared)) return;
        foreach (var (number, player) in new[] { (_shared._playing, _shared._music), _shared._held })
            if (number != 0 && player != null && _shared.Tuned(number) is { } sound) player.VolumeLinear = sound.Item2;
    }

    /// <summary>Un brano, col volume a cui va suonato adesso.</summary>
    private (AudioStreamWav, float)? Tuned(int number) => Find(number) is { } sound ? (sound.Item1, sound.Item2 * Levels.Tune(number, _ambient.Contains(number))) : null;

    /// <summary>Cambia musica; 0 la spegne. Se è già quella, non la fa ricominciare. I tempi sono in passi.</summary>
    public void Music(int number, int rises = 0, int falls = Burroughs.Events.EventStage.MusicYields)
    {
        number &= 0xFFFFFF;
        if (number == _playing) return;
        _playing = number;
        Traced.Note(number == 0 ? "silenzio" : $"musica {number:X3}");
        Fade(_music, falls, gone: true);
        _music = new AudioStreamPlayer();
        _due = null;
        if (number != 0 && _list.TryGetValue(number, out var asked) && Slow(asked.File, null))
        {
            Begin(asked.File, null);
            _due = (number, rises);
            if (IsInsideTree()) AddChild(_music);
        }
        else if (number != 0 && Tuned(number) is { } sound) Start(sound.Item1, sound.Item2, rises);
        else if (IsInsideTree()) AddChild(_music);
    }

    private void Start(AudioStreamWav stream, float volume, int rises)
    {
        (_music.Stream, _music.VolumeLinear) = (stream, volume);
        if (!IsInsideTree()) return; // appena entra nell'albero comincia
        AddChild(_music);
        _music.Play();
        if (rises > 0) Rise(_music, volume, rises);
    }

    /// <summary>
    /// Il volume che cambia un passo alla volta. Nei giri senza schermo no: Godot butta i volumi vecchi dopo un paio di fotogrammi, e quando ne passano migliaia al secondo
    /// il filo dell'audio li sta ancora leggendo (31/12: caduto così, in AudioServer, un giro di ore). Il tempo passa lo stesso.
    /// </summary>
    private static void Slide(Tween tween, AudioStreamPlayer player, float to, double time)
    {
        if (Viewer.Blind) tween.TweenInterval(time); else tween.TweenProperty(player, "volume_linear", to, time);
    }

    private void Rise(AudioStreamPlayer player, float volume, int steps)
    {
        player.VolumeLinear = 0;
        Slide(CreateTween(), player, volume, steps * Tick);
    }

    private void Fade(AudioStreamPlayer player, int steps, bool gone)
    {
        var after = Callable.From(() => { if (!IsInstanceValid(player)) return; if (gone) player.QueueFree(); else player.StreamPaused = true; });
        if (!player.IsInsideTree()) { if (gone) player.Free(); return; }
        if (!player.Playing || steps <= 0) { after.Call(); return; }
        var tween = CreateTween();
        Slide(tween, player, 0, steps * Tick);
        tween.TweenCallback(after);
    }

    /// <summary>Ferma la musica dov'è (0x0029117C): ne arriva un'altra, ma questa può tornare.</summary>
    public void Pause(int falls = Pauses)
    {
        if (_playing == 0) return;
        Settle();
        if (_held.Player != null) Fade(_held.Player, 0, gone: true);
        _held = (_playing, _music);
        Fade(_music, falls, gone: false);
        (_playing, _music) = (0, new AudioStreamPlayer());
        if (IsInsideTree()) AddChild(_music);
    }

    /// <summary>La musica del posto: riprende da dov'era se è quella fermata, altrimenti comincia (0x00287590).</summary>
    public void Resume(int number, int rises = Returns)
    {
        number &= 0xFFFFFF;
        if (number == _playing) return;
        if (_held.Player == null || _held.Number != number)
        {
            if (_held.Player != null) Fade(_held.Player, 0, gone: true);
            _held = default;
            Music(number, rises);
            return;
        }
        Traced.Note($"musica {number:X3}");
        Fade(_music, Burroughs.Events.EventStage.MusicYields, gone: true);
        (_playing, _music, _held) = (number, _held.Player, default);
        _music.StreamPaused = false;
        if (Tuned(number) is { } sound) Rise(_music, sound.Item2, rises);
    }

    /// <summary>--suoni: ogni effetto nel registro, da mettere accanto a quello di Pocky (attrezzi/tasti_campo.py).</summary>
    private static readonly bool Told = Where.Said.Contains("--suoni");

    public void Play(int number) => Ring(number);

    /// <summary>Come Play, ma si può fermare con Silence.</summary>
    public int Ring(int number)
    {
        if (Told) GD.Print($"suono {number:X}, fotogramma {Engine.GetProcessFrames()}");
        if ((number &= 0xFFFFFF) == 0) return 0;
        Traced.Note($"suono {number:X3}");
        if (!IsInsideTree() || Find(number) is not { } sound || sound.Item1 == null) return 0;
        var one = new AudioStreamPlayer { Stream = sound.Item1, VolumeLinear = sound.Item2 * Volumes.Gain(Levels.Effects) };
        AddChild(one);
        int ring = ++_rung;
        _ringing[ring] = one;
        one.Finished += () => Silence(ring);
        one.Play();
        return ring;
    }

    public void Silence(int ring)
    {
        if (!_ringing.Remove(ring, out var one)) return;
        one.Stop();
        one.QueueFree();
    }

    private int _rung;
    private readonly Dictionary<int, AudioStreamPlayer> _ringing = new();

    /// <summary>Un suono che resta in un posto: chi lo chiede lo tiene, ne decide volume e lato, e lo butta via.</summary>
    public Source At(int number)
    {
        if (!_list.TryGetValue(number & 0xFFFFFF, out var s) || Load(s.File, (1, 0)) is not { } left || Load(s.File, (0, 1)) is not { } right) return null;
        Traced.Note($"rumore {number & 0xFFFFFF:X3}");
        return new Source(left, right, s.Volume / 127f * SideReturn.Gain(_sent.GetValueOrDefault(s.File)));
    }

    public sealed partial class Source : Node
    {
        private readonly AudioStreamPlayer _left, _right;
        private readonly float _loud;
        public Source() { }
        internal Source(AudioStream left, AudioStream right, float loud)
        {
            (_left, _right, _loud) = (new AudioStreamPlayer { Stream = left, Autoplay = true, VolumeLinear = 0 }, new AudioStreamPlayer { Stream = right, Autoplay = true, VolumeLinear = 0 }, loud);
            AddChild(_left);
            AddChild(_right);
        }
        public bool Sounding => _left.Playing;
        /// <summary>Lato da -1 a 1.</summary>
        public void Place(float loudness, float side)
        {
            var (left, right) = Burroughs.Field.Ambience.Sides(side);
            Turn(_left, _loud * Levels.Around * loudness * left);
            Turn(_right, _loud * Levels.Around * loudness * right);
        }
        /// <summary>Solo se si sente la differenza, e mai nei giri senza schermo: vedi Slide.</summary>
        private static void Turn(AudioStreamPlayer one, float to)
        {
            if (!Viewer.Blind && (Math.Abs(one.VolumeLinear - to) > 0.001f || to == 0 && one.VolumeLinear > 0)) one.VolumeLinear = to;
        }
    }

    /// <summary>Una delle voci fuori campo del prologo, col suo lato. Possono sovrapporsi.</summary>
    public void Whisper(int row)
    {
        if (row < 0 || row >= _sides.Count || Load($"voci/{_spoken[row]}.bcwav", (_sides[row].Left, _sides[row].Right)) is not { } stream) return;
        var one = new AudioStreamPlayer { Stream = stream, VolumeLinear = _sides[row].Loud };
        AddChild(one);
        one.Finished += one.QueueFree;
        one.Play();
    }

    /// <summary>La voce di una battuta: parte subito, e quella di prima sfuma sotto (0x001066AC).</summary>
    public void Say(int number, int manner = 1)
    {
        if (!IsInsideTree()) return;
        string file = $"voci/{number:D6}.bcwav";
        if (!Slow(file, Middle)) { _dueVoice = null; Speak(file, manner); return; }
        Hush();
        Begin(file, Middle);
        _dueVoice = (file, manner);
    }

    /// <summary>Le voci di un testo che si è appena aperto: si svolgono adesso, così quando tocca a loro partono subito. Quelle di prima mai dette si buttano.</summary>
    public void Foresee(int[] voices)
    {
        if (Hurried || Viewer.Blind) return;
        var files = voices.Select(v => $"voci/{v:D6}.bcwav").ToArray();
        foreach (string old in _foreseen.Except(files)) if (_dueVoice?.File != old) _coming.Remove(Key(old, Middle));
        _foreseen = files;
        foreach (string file in files) Begin(file, Middle);
    }
    private string[] _foreseen = Array.Empty<string>();

    /// <summary>
    /// In quanti passi un suono arriva alle casse. Su Android Godot non lo dice (OpenSL, due fogli da 1024 a 44100, 46 ms, più quelli del sistema): cento millisecondi, a stima.
    /// Con gli auricolari senza fili è di più, e non si può sapere.
    /// </summary>
    public static int Leads => Hurried || Viewer.Blind || Traced.Wanted || Pilot.Filmed ? 0 : (int)Math.Round((OS.HasFeature("android") ? 0.1 : AudioServer.GetOutputLatency()) * 30);

    private void Speak(string file, int manner)
    {
        if (Load(file, Middle) is not { } stream) return;
        Hush();
        var one = _voice = new AudioStreamPlayer { Stream = stream, VolumeLinear = Volumes.Gain(manner == VoiceManner.Soft ? Levels.Voices >> 1 : Levels.Voices) };
        AddChild(one);
        one.Finished += one.QueueFree;
        one.Play();
        (_kept, _began) = (manner == VoiceManner.Kept, Engine.GetProcessFrames());
    }

    /// <summary>Quanto ci mette a tacere una voce tagliata: tre fotogrammi (0x001068B4, visto anche in Pocky).</summary>
    private const float Fades = 3 / 30f;
    private bool _kept;

    public void Hush()
    {
        _dueVoice = null;
        if (_kept || !IsInstanceValid(_voice) || !_voice.Playing) return;
        var one = _voice;
        _voice = null;
        var falls = one.CreateTween();
        Slide(falls, one, 0, Fades);
        falls.TweenCallback(Callable.From(one.QueueFree));
    }
    /// <summary>Il pilota corre più del suono: per lui una voce dura i suoi fotogrammi, trenta al secondo, se no non finirebbe mai.</summary>
    public bool Speaking => _dueVoice != null || IsInstanceValid(_voice) && _voice.Playing && (!Hurried || Engine.GetProcessFrames() - _began < _voice.Stream.GetLength() * 30);
    private static readonly bool Hurried = Viewer.Argument("pilota") != null || Viewer.Argument("scimmia") != null;
    private ulong _began;

    private (AudioStreamWav, float)? Find(int number) => _list.TryGetValue(number, out var s) && Load(s.File, null) is { } stream ? (stream, s.Volume / 127f * Share(stream) * SideReturn.Gain(_sent.GetValueOrDefault(s.File))) : null;

    /// <summary>
    /// Ogni suono a un canale sta in mezzo, e in mezzo da ogni parte ne esce 0,707, come per le voci. Quelli a due canali, brani o onde, ne hanno uno per parte e intero.
    /// Misurato in Pocky nella memoria del processore sonoro (attrezzi/voci_dsp.py): brano 010, volume 96, 0,589 per parte; brano 0B7, a un canale, 0,446; voce 0,885.
    /// </summary>
    private static float Share(AudioStreamWav stream) => stream.Stereo ? 1 : Burroughs.Field.Ambience.Middle;

    /// <summary>Un suono già svolto in campioni: conti sui byte, che può fare qualunque filo.</summary>
    private sealed record Unrolled(int Rate, bool Two, byte[] Bytes, bool Loops, int Start, int Length, string Fault = null);
    private readonly Dictionary<string, Task<Unrolled>> _coming = new();

    private const int Tunes = 6;
    private readonly List<string> _tunes = new();

    private static string Key(string file, (float Left, float Right)? sides) => $"{file}|{sides}";

    /// <summary>Comincia a svolgere un brano o un effetto che servirà: un brano intero sono venti mega, e sul filo del gioco si vedeva fermarsi tutto.</summary>
    public void Begin(int number)
    {
        if (_list.TryGetValue(number & 0xFFFFFF, out var s)) Begin(s.File, null);
    }

    private void Begin(string file, (float Left, float Right)? sides)
    {
        string key = Key(file, sides), path = Path.Combine(_folder, file);
        if (_loaded.ContainsKey(key) || _coming.ContainsKey(key) || !GameFiles.Exists(path)) return;
        int sent = _sent.GetValueOrDefault(file);
        _coming[key] = Task.Run(() => Unroll(path, sides, sent));
    }

    private static Unrolled Unroll(string path, (float Left, float Right)? sides, int sent)
    {
        CtrWave wave;
        try { wave = CtrWave.Parse(GameFiles.ReadAllBytes(path)); }
        catch (Exception e) when (e is InvalidDataException or IOException) { return new(0, false, null, false, 0, 0, e.Message); }
        bool two = sides != null || wave.Channels.Length > 1;
        short[] Side(int channel) => SideReturn.Mix(wave.Channels[channel], wave.Rate, sent, wave.Loops ? wave.LoopStart : -1);
        short[] left = Side(0), right = wave.Channels.Length > 1 ? Side(1) : left;
        var (l, r) = sides ?? (1f, 1f);
        var mixed = new short[left.Length * (two ? 2 : 1)];
        if (!two) left.CopyTo(mixed, 0);
        else for (int i = 0; i < left.Length; i++) (mixed[i * 2], mixed[i * 2 + 1]) = ((short)(left[i] * l), (short)(right[i] * r));
        var bytes = new byte[mixed.Length * 2];
        Buffer.BlockCopy(mixed, 0, bytes, 0, bytes.Length);
        return new(wave.Rate, two, bytes, wave.Loops, wave.LoopStart, wave.Length);
    }

    /// <summary>Un suono pronto. Se lo si sta già svolgendo lo si aspetta.</summary>
    private AudioStreamWav Load(string file, (float Left, float Right)? sides)
    {
        // Le voci sono ottomila e di solito se ne sente una volta sola: non si tengono.
        bool keeps = !file.StartsWith("voci", StringComparison.Ordinal);
        string key = Key(file, sides);
        if (_loaded.TryGetValue(key, out var known)) return known;
        string path = Path.Combine(_folder, file);
        if (!GameFiles.Exists(path)) return _loaded[key] = null;
        var one = _coming.Remove(key, out var making) ? making.GetAwaiter().GetResult() : Unroll(path, sides, _sent.GetValueOrDefault(file));
        if (one.Fault != null) { GD.PrintErr($"{file}: {one.Fault}"); return _loaded[key] = null; }
        var stream = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = one.Rate, Stereo = one.Two, Data = one.Bytes,
            LoopMode = one.Loops ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled, LoopBegin = one.Start, LoopEnd = one.Length,
        };
        if (!keeps) return stream;
        _loaded[key] = stream;
        if (!file.StartsWith("brani", StringComparison.Ordinal)) return stream;
        // Un brano svolto sono venti mega: si tengono gli ultimi, e chi suona tiene il suo.
        _tunes.Add(key);
        if (_tunes.Count > Tunes) { _loaded.Remove(_tunes[0]); _tunes.RemoveAt(0); }
        return stream;
    }

    /// <summary>Se per averlo bisogna fermarsi: chi gioca da solo può, chi guarda no.</summary>
    private bool Slow(string file, (float Left, float Right)? sides) => !Hurried && !Viewer.Blind && !_loaded.ContainsKey(Key(file, sides)) && GameFiles.Exists(Path.Combine(_folder, file))
        && !(_coming.TryGetValue(Key(file, sides), out var making) && making.IsCompleted);

    /// <summary>La musica chiesta e non ancora svolta, e la voce: partono appena pronte, una manciata di fotogrammi dopo.</summary>
    private (int Number, int Rises)? _due;
    private (string File, int Manner)? _dueVoice;

    public override void _Process(double delta)
    {
        if (_due is { } tune && !Slow(_list[tune.Number].File, null)) Settle();
        if (_dueVoice is { } line && !Slow(line.File, Middle)) { _dueVoice = null; Speak(line.File, line.Manner); }
    }

    /// <summary>La musica in arrivo comincia adesso.</summary>
    private void Settle()
    {
        if (_due is not { } tune) return;
        _due = null;
        _music.QueueFree();
        _music = new AudioStreamPlayer();
        if (Tuned(tune.Number) is { } sound) Start(sound.Item1, sound.Item2, tune.Rises); else if (IsInsideTree()) AddChild(_music);
    }
    private static readonly (float, float) Middle = (0.707f, 0.707f);
}
