using IslandEconomyRTS.Client.Audio;

namespace IslandEconomyRTS.Tests.Core;

public class AudioDebugTests
{
    [Fact]
    public void Stable_keys_name_the_sound_and_the_variant()
    {
        Assert.Equal("ambience/harbour", AudioCue.Key(SoundId.Harbour));
        Assert.Equal("ui/order", AudioCue.Key(SoundId.Order));
        Assert.Equal("music/game_1", AudioCue.Key(SoundId.GameMusic1));
        Assert.Equal("ui/click", AudioCue.Key(SoundId.Click));
        Assert.Equal("ui/click_2", AudioCue.Key(SoundId.Click, 1));
        Assert.Equal("world/chop_3", AudioCue.Key(SoundId.Chop, 2));
    }

    [Fact]
    public void Keys_parse_back_to_the_same_sound()
    {
        Assert.True(AudioCue.TryParse("ambience/harbour", out var harbour, out var plain));
        Assert.Equal(SoundId.Harbour, harbour);
        Assert.Equal(-1, plain);
        Assert.True(AudioCue.TryParse("ui/click_2", out var click, out var variant));
        Assert.Equal(SoundId.Click, click);
        Assert.Equal(1, variant);
        Assert.False(AudioCue.TryParse("ui/click_9", out _, out _));
        Assert.False(AudioCue.TryParse("harbour", out _, out _));
    }

    [Fact]
    public void The_log_keeps_the_newest_lines_and_filters_them()
    {
        var log = new AudioLog();
        for (var i = 0; i < AudioCue.LogCapacity + 3; i++)
            log.Add(new AudioLogEntry(i, SoundId.Order, -1, "ui/order", "ui", i % 2 == 0 ? "played" : "cooldown", 0, 0, false));
        log.Add(new AudioLogEntry(999, SoundId.Chop, 0, "world/chop_1", "world", "played", 4, 8, true));
        Assert.Equal(AudioCue.LogCapacity, log.Count);
        var played = log.Filtered("order", AudioBus.Interface, playedOnly: true);
        Assert.All(played, e => Assert.Equal("played", e.Result));
        Assert.DoesNotContain(played, e => e.Id == SoundId.Chop);
        var chop = log.Filtered("chop", null, playedOnly: false);
        Assert.Single(chop);
        Assert.Contains("world/chop_1", log.Dump("chop", null, false));
    }

    [Fact]
    public void Solo_mutes_the_other_game_buses()
    {
        AudioDebug.End();
        Assert.False(AudioDebug.BusMuted(AudioBus.Music));
        AudioDebug.PlaySolo(SoundId.Harbour);
        Assert.True(AudioDebug.BusMuted(AudioBus.Music));
        Assert.True(AudioDebug.BusMuted(AudioBus.Ambience));
        Assert.Equal("Solo ambience/harbour", AudioDebug.StatusText());
        AudioDebug.PlayBus(AudioBus.Ambience);
        Assert.False(AudioDebug.BusMuted(AudioBus.Ambience));
        Assert.True(AudioDebug.BusMuted(AudioBus.Music));
        AudioDebug.ClearSolo();
        Assert.False(AudioDebug.SoloActive);
        AudioDebug.End();
    }
}
