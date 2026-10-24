using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Contracts.Models;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Configuration;
using Lingarr.Server.Modules.Settings;
using Lingarr.Server.Modules.Translation;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Modules.Translation;

/// <summary>
/// R10-1: the dispatch plan carries the parsed per-service language-pair
/// allowlist, re-read on every PrepareAsync so configuration changes apply
/// to resumed requests too. Missing, blank, empty-map and unparsable stored
/// values all yield a null filter — the historical behaviour.
/// </summary>
public class TranslationPipelineTests
{
    private readonly Mock<ITranslationService> _service = new();
    private readonly FakeSettingService _settings = new();

    private TranslationPipeline CreatePipeline()
    {
        _service
            .Setup(service => service.GetLanguagePair(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LanguagePair { Source = "en", Target = "zh", Tier = MatchTier.Exact });

        var factory = new Mock<ITranslationServiceFactory>();
        factory
            .Setup(f => f.CreateTranslationServices(It.IsAny<IReadOnlyList<string>>()))
            .Returns(new List<TranslationServiceEntry>
            {
                new("openai", _service.Object, null)
            });

        return new TranslationPipeline(
            _settings,
            factory.Object,
            new Mock<IProgressService>().Object,
            new Mock<IAsyncTranslationRegistry>().Object,
            new Mock<ITranslationRequestEventService>().Object,
            NullLogger<TranslationPipeline>.Instance);
    }

    [Fact]
    public async Task PrepareAsync_WithLanguagePairsSetting_ParsesFilterIntoDispatch()
    {
        _settings.Values[SettingKeys.Translation.ServiceType] = "openai";
        _settings.Values[SettingKeys.Translation.ServiceLanguagePairs] =
            "{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"zh\"]}}";
        var pipeline = CreatePipeline();

        var dispatch = await pipeline.PrepareAsync();

        Assert.NotNull(dispatch.LanguagePairFilter);
        Assert.True(dispatch.LanguagePairFilter!.TryGet("deepl", out var sources, out var targets));
        Assert.Equal(new[] { "en" }, sources);
        Assert.Equal(new[] { "zh" }, targets);
    }

    [Fact]
    public async Task PrepareAsync_SettingRowMissing_FilterIsNull()
    {
        // no seeded row exists for the key; GetSettings omits it entirely
        _settings.Values[SettingKeys.Translation.ServiceType] = "openai";
        var pipeline = CreatePipeline();

        var dispatch = await pipeline.PrepareAsync();

        Assert.Null(dispatch.LanguagePairFilter);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"deepl\": ")]
    public async Task PrepareAsync_BlankEmptyOrUnparsableValue_FilterIsNull(string stored)
    {
        _settings.Values[SettingKeys.Translation.ServiceType] = "openai";
        _settings.Values[SettingKeys.Translation.ServiceLanguagePairs] = stored;
        var pipeline = CreatePipeline();

        var dispatch = await pipeline.PrepareAsync();

        // a hand-corrupted row must not break dispatch preparation
        Assert.Null(dispatch.LanguagePairFilter);
    }

    /// <summary>
    /// Mirrors the production write side: only rows that exist are returned,
    /// missing keys are absent from the dictionary (PrepareAsync must use
    /// TryGetValue, never the indexer).
    /// </summary>
    private sealed class FakeSettingService : ISettingService
    {
        public Dictionary<string, string> Values { get; } = new();

        public event SettingChangedHandler? SettingChanged
        {
            add { }
            remove { }
        }

        public Task<string?> GetSetting(string key) =>
            Task.FromResult(Values.GetValueOrDefault(key));

        public Task<Dictionary<string, string>> GetSettings(IEnumerable<string> keys) =>
            Task.FromResult(keys.ToDictionary(key => key, key => Values.GetValueOrDefault(key, string.Empty)));

        public Task<bool> SetSetting(string key, string value) => Task.FromResult(true);
        public Task<bool> SetSettings(Dictionary<string, string> settings) => Task.FromResult(true);
        public Task<List<T>> GetSettingAsJson<T>(string key) where T : class => Task.FromResult(new List<T>());
        public Task<bool> SetEncryptedSetting(string key, string value) => Task.FromResult(true);
        public Task<string?> GetEncryptedSetting(string key) => Task.FromResult<string?>(null);
        public Task<Dictionary<string, bool>> GetEncryptedSettingStates(IEnumerable<string> keys) =>
            Task.FromResult(new Dictionary<string, bool>());
    }
}
