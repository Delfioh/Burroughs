using Burroughs.Events;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

/// <summary>Le finestre dei menu che non chiedono niente: si salva e si carica (0x001C8D28).</summary>
public class InquiryTests
{
    [Fact]
    public void MentreCaricaITastiNonValgono()
    {
        var ask = new Inquiry();
        int done = 0, steps = 0;
        ask.Pass(new DialoguePage("", "Do not turn off the system while loading.", 0), 31, () => done++);
        while (ask.Passing)
        {
            Assert.True(ask.Busy);
            Assert.False(ask.Listens);
            ask.Press();
            ask.Back();
            Assert.False(ask.Move(1));
            ask.Step();
            steps++;
        }
        Assert.Equal((31, 0), (steps, done)); // la frase si chiude ancora
        for (int i = 0; i <= StageMessage.Closes; i++) ask.Step();
        Assert.Equal((1, false), (done, ask.Busy));
    }

    [Fact]
    public void LaFraseÈGiàTuttaScritta()
    {
        var ask = new Inquiry();
        ask.Pass(new DialoguePage("", "Do not turn off the system while loading.", 0), 31, () => { });
        for (int i = 0; i <= StageMessage.Opens + StageMessage.Pauses; i++) ask.Step();
        Assert.True(ask.Stage.Message!.Written);
    }

    [Fact]
    public void SenzaFraseSiVaAvantiAllUltimoPasso()
    {
        var ask = new Inquiry();
        bool done = false;
        ask.Pass(null, 10, () => { done = true; ask.Ask(new[] { new DialoguePage("", "Save complete.", 0) }, System.Array.Empty<string>(), 0, _ => { }); });
        for (int i = 0; i < 9; i++) ask.Step();
        Assert.False(done);
        ask.Step();
        Assert.Equal((true, true, false), (done, ask.Busy, ask.Passing));
    }
}
