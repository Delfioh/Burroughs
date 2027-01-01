using System;
using System.IO;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class ProbeTests
{
    [Fact]
    public void LaSondaFinisceAncheConFileRotti()
    {
        string dir = Directory.CreateTempSubdirectory("sonda").FullName;
        try
        {
            string rom = Path.Combine(dir, "gioco", "romfs"), to = Path.Combine(dir, "uscita");
            var demon = new byte[148 * 3];
            demon[148 + 3] = 12;           // livello
            demon[148 * 2 + 3] = 200;      // livello impossibile
            Put("battle/NKMBaseTable.tbb", Fake.Tbcr((148, demon), (168, new byte[168])));
            Put("battle/rotto.tbb", new byte[] { 1, 2, 3 });
            Put("event/e001/e001.bf", Fake.Flw0("main", (Op.Comm, 0x57, 0), (Op.End, 0, 0)));
            Put("event/e002/e002.bf", new byte[40]);
            Put("model/vuoto.bam", new byte[32]);
            Put("battle/devil/en001.bin", Fake.Nkdw("en001"));
            Put("battle/devil/en002.bin", Fake.Nkdw("manca"));
            Put("battle/devil/en003.bin", new byte[] { 1, 2, 3 });
            Put("tex/stex/DevilGtix/en001.stex", Fake.Stex(8, 8));
            Put("map/a.col", Fake.Map4());
            Put("map/b.col", System.Array.Empty<byte>());
            Put("battle/arngmt/01.earg", new byte[] { 0x53, 0x54, 0x45, 0x58, 1, 2, 3, 4, 5 });
            Put("model/rotto.bcmdl", "CGFX, ma non davvero"u8.ToArray());

            Assert.Equal(0, Burroughs.Probe.Program.Main(new[] { Path.Combine(dir, "gioco"), "--uscita", to }));
            string report = File.ReadAllText(Path.Combine(to, "rapporto.txt"));
            Assert.DoesNotContain("INTERROTTA", report);
            Assert.Contains("NKMBaseTable.tbb [0] demoni, 148 byte: uguale, 3 righe", report);
            Assert.Contains("resistenze possibili: 1 su 2", report);
            Assert.Contains("Script .bf letti: 1, non letti: 1", report);
            Assert.Contains("057: 1, 1", report);
            Assert.Contains("Letti: 0, senza modello: 2, non letti: 0", report);
            Assert.Contains("senza CGFX, 1 volte: comincia con \"CGFX\", meno di 256 byte", report);
            Assert.Contains("battle/arngmt/01.earg, 9 byte, \"STEX", report);
            Assert.Contains("Nemici letti: 2, pronti con la loro texture: 1, pose: 4", report);
            Assert.Contains("La sua texture non c'è. (primo: battle/devil/en002.bin)", report);
            Assert.Contains("Collisioni: 1 mappe, 2 facce di pavimento, 1 di parete", report);
            Assert.True(File.Exists(Path.Combine(to, "battaglia", "nemici", "en001.png")));
            Assert.Contains("53544558 01020304 05", report);

            void Put(string name, byte[] data)
            {
                string path = Path.Combine(rom, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, data);
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ArgomentiSbagliati()
    {
        Assert.Equal(2, Burroughs.Probe.Program.Main(Array.Empty<string>()));
        Assert.Equal(2, Burroughs.Probe.Program.Main(new[] { "x", "--boh" }));
        Assert.Equal(1, Burroughs.Probe.Program.Main(new[] { Path.GetTempPath() }));
    }
}
