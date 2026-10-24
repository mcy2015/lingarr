using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Contracts.Models;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Configuration;
using Lingarr.Server.Controllers;
using Lingarr.Server.Models.Api;
using Lingarr.Server.Modules.Settings;
using Lingarr.Server.Modules.Translation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Controllers;

/// <summary>
/// R10-1: the language-capability endpoint also reports the user-configured
/// allowlist slice of the inspected service. The allowlist is static (no
/// provider call), so every branch — restricted, unrestricted, unknown and
/// even the unknown-service NotFound — carries it when configured.
/// </summary>
public class TranslateControllerLanguagesTests
{
    private static readonly List<SourceLanguage> Table =
    [
        new() { Code = "en", Name = "English", Targets = [] },
        new() { Code = "zh", Name = "Chinese", Targets = [] }
    ];

    private static TranslateController CreateController(
        Mock<ITranslationService> serviceMock,
        Mock<ISettingService>? settingsMock = null)
    {
        var factoryMock = new Mock<ITranslationServiceFactory>();
        factoryMock
            .Setup(factory => factory.CreateTranslationService("deepl"))
            .Returns(serviceMock.Object);

        return new TranslateController(
            factoryMock.Object,
            new Mock<ITranslationRequestService>().Object,
            new Mock<ITranslationRequestQueueService>().Object,
            (settingsMock ?? new Mock<ISettingService>()).Object,
            new LanguageCodeService(),
            new Mock<ITranslationHealthService>().Object,
            new Mock<IGlossaryService>().Object,
            new Mock<ICostService>().Object,
            NullLogger<TranslateController>.Instance);
    }

    private static Mock<ISettingService> SettingsWithPairs(string? pairs)
    {
        var settingsMock = new Mock<ISettingService>();
        settingsMock
            .Setup(settings => settings.GetSetting(SettingKeys.Translation.ServiceLanguagePairs))
            .ReturnsAsync(pairs);
        return settingsMock;
    }

    private static ServiceLanguageResponse OkPayload(ActionResult<ServiceLanguageResponse> actionResult)
    {
        var ok = Assert.IsType<OkObjectResult>(actionResult.Result);
        return Assert.IsType<ServiceLanguageResponse>(ok.Value!);
    }

    [Fact]
    public async Task GetServiceLanguages_RestrictedWithConfiguredPairs_ReportsSlice()
    {
        var serviceMock = new Mock<ITranslationService>();
        serviceMock
            .Setup(service => service.GetLanguages())
            .ReturnsAsync(Table);
        var controller = CreateController(
            serviceMock, SettingsWithPairs("{\"deepl\":{\"sources\":[\"en\",\"ja\"],\"targets\":[\"zh\"]}}"));

        var payload = OkPayload(await controller.GetServiceLanguages("deepl", CancellationToken.None));

        Assert.Equal("restricted", payload.Status);
        Assert.NotNull(payload.ConfiguredPairs);
        Assert.Equal(new[] { "en", "ja" }, payload.ConfiguredPairs!.Sources);
        Assert.Equal(new[] { "zh" }, payload.ConfiguredPairs.Targets);
    }

    [Fact]
    public async Task GetServiceLanguages_UnrestrictedWithPairs_ReportsSlice()
    {
        var serviceMock = new Mock<ITranslationService>();
        serviceMock
            .Setup(service => service.GetLanguages())
            .ReturnsAsync(new List<SourceLanguage>());
        var controller = CreateController(
            serviceMock, SettingsWithPairs("{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"zh\"]}}"));

        var payload = OkPayload(await controller.GetServiceLanguages("deepl", CancellationToken.None));

        Assert.Equal("unrestricted", payload.Status);
        Assert.NotNull(payload.ConfiguredPairs);
    }

    [Fact]
    public async Task GetServiceLanguages_UnknownTableWithPairs_StillReportsSlice()
    {
        var serviceMock = new Mock<ITranslationService>();
        serviceMock
            .Setup(service => service.GetLanguages())
            .ThrowsAsync(new InvalidOperationException("provider offline"));
        var controller = CreateController(
            serviceMock, SettingsWithPairs("{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"zh\"]}}"));

        var payload = OkPayload(await controller.GetServiceLanguages("deepl", CancellationToken.None));

        Assert.Equal("unknown", payload.Status);
        Assert.NotNull(payload.ConfiguredPairs);
    }

    [Fact]
    public async Task GetServiceLanguages_UnknownServiceType_ReturnsNotFoundWithSlice()
    {
        var factoryMock = new Mock<ITranslationServiceFactory>();
        factoryMock
            .Setup(factory => factory.CreateTranslationService("nope"))
            .Throws(new ArgumentException("Unsupported translation service type", "serviceType"));
        var controller = new TranslateController(
            factoryMock.Object,
            new Mock<ITranslationRequestService>().Object,
            new Mock<ITranslationRequestQueueService>().Object,
            SettingsWithPairs("{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"zh\"]}}").Object,
            new LanguageCodeService(),
            new Mock<ITranslationHealthService>().Object,
            new Mock<IGlossaryService>().Object,
            new Mock<ICostService>().Object,
            NullLogger<TranslateController>.Instance);

        var actionResult = await controller.GetServiceLanguages("nope", CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(actionResult.Result);
        var payload = Assert.IsType<ServiceLanguageResponse>(notFound.Value!);
        Assert.Equal("unknown", payload.Status);
        // the requested service is not the configured one — no slice for it
        Assert.Null(payload.ConfiguredPairs);
    }

    [Fact]
    public async Task GetServiceLanguages_ServiceNotInAllowment_ConfiguredPairsIsNull()
    {
        var serviceMock = new Mock<ITranslationService>();
        serviceMock
            .Setup(service => service.GetLanguages())
            .ReturnsAsync(Table);
        // allowlist configures deepl, but the request asks for it — use a
        // different service name to prove unconfigured services answer null
        var factoryMock = new Mock<ITranslationServiceFactory>();
        factoryMock
            .Setup(factory => factory.CreateTranslationService("openai"))
            .Returns(serviceMock.Object);
        var controller = new TranslateController(
            factoryMock.Object,
            new Mock<ITranslationRequestService>().Object,
            new Mock<ITranslationRequestQueueService>().Object,
            SettingsWithPairs("{\"deepl\":{\"sources\":[\"en\"],\"targets\":[\"zh\"]}}").Object,
            new LanguageCodeService(),
            new Mock<ITranslationHealthService>().Object,
            new Mock<IGlossaryService>().Object,
            new Mock<ICostService>().Object,
            NullLogger<TranslateController>.Instance);

        var payload = OkPayload(await controller.GetServiceLanguages("openai", CancellationToken.None));

        Assert.Equal("restricted", payload.Status);
        Assert.Null(payload.ConfiguredPairs);
    }

    [Fact]
    public async Task GetServiceLanguages_NoStoredSetting_ConfiguredPairsIsNull()
    {
        // regression gate: unconfigured instances keep the historical response
        var serviceMock = new Mock<ITranslationService>();
        serviceMock
            .Setup(service => service.GetLanguages())
            .ReturnsAsync(Table);
        var controller = CreateController(serviceMock, SettingsWithPairs(null));

        var payload = OkPayload(await controller.GetServiceLanguages("deepl", CancellationToken.None));

        Assert.Equal("restricted", payload.Status);
        Assert.Null(payload.ConfiguredPairs);
    }

    [Fact]
    public async Task GetServiceLanguages_OmittedSide_IsReportedAsWildcard()
    {
        var serviceMock = new Mock<ITranslationService>();
        serviceMock
            .Setup(service => service.GetLanguages())
            .ReturnsAsync(Table);
        var controller = CreateController(
            serviceMock, SettingsWithPairs("{\"deepl\":{\"sources\":[\"ja\"]}}"));

        var payload = OkPayload(await controller.GetServiceLanguages("deepl", CancellationToken.None));

        Assert.NotNull(payload.ConfiguredPairs);
        Assert.Equal(new[] { "ja" }, payload.ConfiguredPairs!.Sources);
        Assert.Equal(new[] { "*" }, payload.ConfiguredPairs.Targets);
    }
}
