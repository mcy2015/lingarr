using System;
using System.Collections.Generic;
using Lingarr.Server.Modules.Translation;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Modules.Translation;

/// <summary>
/// R10-1 per-service language-pair allowlist: parsing tolerance (a corrupt
/// stored row means "not configured", never a throw), the coarse tier-style
/// matching mirrored from the client chainCoverage.codeMatches helper, and
/// the write-side JSON validation used by SettingController.
/// </summary>
public class ServiceLanguagePairFilterTests
{
    // ===== Parse =====

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_NullOrBlank_ReturnsNull(string? raw)
    {
        Assert.Null(ServiceLanguagePairFilter.Parse(raw));
    }

    [Fact]
    public void Parse_EmptyMap_ReturnsNull()
    {
        Assert.Null(ServiceLanguagePairFilter.Parse("{}"));
    }

    [Fact]
    public void Parse_SingleService_ReturnsRawListsAsWritten()
    {
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"zh\"]}}");

        Assert.NotNull(filter);
        Assert.True(filter!.TryGet("deepl", out var sources, out var targets));
        Assert.Equal(new[] { "en" }, sources);
        Assert.Equal(new[] { "zh" }, targets);
    }

    [Fact]
    public void Parse_MultipleServices_LookupIsCaseInsensitive()
    {
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"zh\"]},\"openai\":{\"sources\":[\"ja\"],\"targets\":[\"zh\"]}}");

        Assert.NotNull(filter);
        Assert.True(filter!.TryGet("deepl", out _, out _));
        // chain entry names come from the factory; matching ignores case
        Assert.True(filter.TryGet("DeepL", out _, out _));
        Assert.True(filter.TryGet("openai", out var sources, out _));
        Assert.Equal(new[] { "ja" }, sources);
        Assert.False(filter.TryGet("libretranslate", out _, out _));
    }

    [Fact]
    public void Parse_UnparsableValue_ReturnsNullAndLogsWarning()
    {
        var logger = new Mock<ILogger>();

        var filter = ServiceLanguagePairFilter.Parse("{\"deepl\": ", logger.Object);

        Assert.Null(filter);
        logger.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state.ToString()!.Contains("language pair")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public void Parse_NonObjectRoot_ReturnsNull()
    {
        Assert.Null(ServiceLanguagePairFilter.Parse("[\"en\"]"));
    }

    [Fact]
    public void Parse_OmittedSide_IsWildcardInRawFormAndMatching()
    {
        var filter = ServiceLanguagePairFilter.Parse("{\"deepl\":{\"sources\":[\"en\"]}}");

        Assert.NotNull(filter);
        Assert.True(filter!.TryGet("deepl", out _, out var targets));
        Assert.Equal(new[] { "*" }, targets);
        // the target side is unconstrained
        Assert.True(filter.IsAllowed("deepl", "en", "anything"));
        // but the source side still narrows
        Assert.False(filter.IsAllowed("deepl", "ja", "zh"));
    }

    [Fact]
    public void Parse_StoredInvalidCode_IsDroppedNotFatal()
    {
        // Only reachable by hand-editing the database row (the write side
        // rejects such codes); the code is dropped so the service stays
        // restricted to the valid remainder instead of opening up.
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[\"not-a-lang!\",\"en\"],\"targets\":[\"zh\"]}}");

        Assert.NotNull(filter);
        Assert.False(filter!.IsAllowed("deepl", "ja", "zh"));
        Assert.True(filter.IsAllowed("deepl", "en", "zh"));
    }

    // ===== IsAllowed =====

    [Fact]
    public void IsAllowed_ServiceNotConfigured_ReturnsNull()
    {
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"zh\"]}}");

        // null = no user constraint, caller falls through to the capability table
        Assert.Null(filter!.IsAllowed("openai", "ja", "zh"));
    }

    [Fact]
    public void IsAllowed_PairInsideCrossProduct_True()
    {
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[\"en\",\"ja\"],\"targets\":[\"zh\"]}}");

        Assert.True(filter!.IsAllowed("deepl", "en", "zh"));
        Assert.True(filter.IsAllowed("deepl", "ja", "zh"));
    }

    [Fact]
    public void IsAllowed_PairOutsideCrossProduct_False()
    {
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[\"en\",\"ja\"],\"targets\":[\"zh\"]}}");

        Assert.False(filter!.IsAllowed("deepl", "en", "es"));
        Assert.False(filter.IsAllowed("deepl", "fr", "zh"));
    }

    [Fact]
    public void IsAllowed_RegionalRequestMatchesNeutralConfig()
    {
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"zh\"]}}");

        Assert.True(filter!.IsAllowed("deepl", "en-US", "zh"));
    }

    [Fact]
    public void IsAllowed_NeutralRequestMatchesRegionalConfig()
    {
        // symmetric root match — mirrors chainCoverage.codeMatches
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[\"en-US\"],\"targets\":[\"zh\"]}}");

        Assert.True(filter!.IsAllowed("deepl", "en", "zh"));
    }

    [Fact]
    public void IsAllowed_LegacyChineseCodes_MatchByNeutralRoot()
    {
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[\"zh-CN\"],\"targets\":[\"en\"]}}");

        // coarse on purpose: the root "zh" matches, exactly like the client helper
        Assert.True(filter!.IsAllowed("deepl", "zh", "en"));
    }

    [Fact]
    public void IsAllowed_WildcardSourceSide_AdmitsAnySource()
    {
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"openai\":{\"sources\":[\"*\"],\"targets\":[\"zh\"]}}");

        Assert.True(filter!.IsAllowed("openai", "ja", "zh"));
        Assert.True(filter.IsAllowed("openai", "ko", "zh"));
        Assert.False(filter.IsAllowed("openai", "ja", "en"));
    }

    [Fact]
    public void IsAllowed_ExplicitlyEmptySide_AdmitsNothing()
    {
        // fail-closed: an explicit empty array is not a wildcard
        var filter = ServiceLanguagePairFilter.Parse(
            "{\"deepl\":{\"sources\":[],\"targets\":[\"zh\"]}}");

        Assert.False(filter!.IsAllowed("deepl", "en", "zh"));
    }

    // ===== ValidateJson =====

    [Fact]
    public void ValidateJson_ValidMap_ReturnsNull()
    {
        Assert.Null(ServiceLanguagePairFilter.ValidateJson(
            "{\"deepl\":{\"sources\":[\"en\",\"ja\"],\"targets\":[\"zh\"]},\"openai\":{\"targets\":[\"zh\"]}}"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    public void ValidateJson_ClearingValues_ReturnsNull(string json)
    {
        // blank/empty clears the allowlist; the read side treats it as not configured
        Assert.Null(ServiceLanguagePairFilter.ValidateJson(json));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"deepl\": ")]
    public void ValidateJson_UnparsableJson_ReturnsError(string json)
    {
        Assert.NotNull(ServiceLanguagePairFilter.ValidateJson(json));
    }

    [Fact]
    public void ValidateJson_NonObjectRoot_ReturnsError()
    {
        Assert.NotNull(ServiceLanguagePairFilter.ValidateJson("[\"en\"]"));
    }

    [Fact]
    public void ValidateJson_InvalidCode_ReturnsErrorNamingCodeAndService()
    {
        var error = ServiceLanguagePairFilter.ValidateJson(
            "{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"not-a-lang!\"]}}");

        Assert.NotNull(error);
        Assert.Contains("deepl", error);
        Assert.Contains("not-a-lang!", error);
        Assert.Contains("targets", error);
    }

    [Fact]
    public void ValidateJson_WildcardPasses()
    {
        Assert.Null(ServiceLanguagePairFilter.ValidateJson(
            "{\"openai\":{\"sources\":[\"*\"],\"targets\":[\"*\"]}}"));
    }

    [Fact]
    public void ValidateJson_SideNotAnArray_ReturnsError()
    {
        Assert.NotNull(ServiceLanguagePairFilter.ValidateJson(
            "{\"deepl\":{\"sources\":\"en\"}}"));
    }

    [Fact]
    public void ValidateJson_NonStringValueInSide_ReturnsError()
    {
        Assert.NotNull(ServiceLanguagePairFilter.ValidateJson(
            "{\"deepl\":{\"sources\":[42]}}"));
    }

    [Fact]
    public void ValidateJson_ServiceValueNotAnObject_ReturnsError()
    {
        Assert.NotNull(ServiceLanguagePairFilter.ValidateJson(
            "{\"deepl\":[\"en\"]}"));
    }
}
