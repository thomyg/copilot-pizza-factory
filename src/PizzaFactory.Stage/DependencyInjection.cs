using Azure.AI.OpenAI;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace PizzaFactory.Stage;

public static class DependencyInjection
{
    /// <summary>
    /// The stage media store alone (the web app's postcard, the MCP server's links): blob when
    /// Stage:MediaAccount is set, memory otherwise.
    /// </summary>
    public static IServiceCollection AddStageMedia(this IServiceCollection services, IConfiguration configuration)
    {
        var options = Bind(configuration);
        services.TryAddSingleton(options);
        services.TryAddSingleton<TokenCredential>(_ => CredentialFor(options));
        if (options.MediaAccount is { } account)
        {
            services.TryAddSingleton<IStageMediaStore>(sp =>
                new BlobStageMediaStore(new BlobServiceClient(account, sp.GetRequiredService<TokenCredential>()), options.MediaContainer));
        }
        else
        {
            services.TryAddSingleton<IStageMediaStore, InMemoryStageMediaStore>();
        }

        return services;
    }

    /// <summary>
    /// The whole stage door: hearing, reading, the bouncer is expected to be registered already,
    /// and an order store. Without a model endpoint the heuristic reader takes the orders; without
    /// a speech endpoint nothing can be heard and the voice door answers 503.
    /// </summary>
    public static IServiceCollection AddStageIntake(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddStageMedia(configuration);
        var options = Bind(configuration);
        var signal = configuration.GetSection(StageSignalOptions.SectionName).Get<StageSignalOptions>() ?? new StageSignalOptions();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(signal);
        services.AddHttpClient<HttpStageSignals>();
        services.AddSingleton<IStageSignals>(sp => signal.SignalUrl is null
            ? new NullStageSignals()
            : new HttpStageSignals(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(HttpStageSignals)),
                signal,
                sp.GetRequiredService<ILogger<HttpStageSignals>>(),
                sp.GetRequiredService<TokenCredential>()));

        services.AddHttpClient(nameof(FastTranscriber), c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddSingleton<IStageTranscriber>(sp => new FastTranscriber(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(FastTranscriber)), sp.GetRequiredService<TokenCredential>(), options));

        if (options.ChatEndpoint is { } chatEndpoint)
        {
            services.AddKeyedSingleton<IChatClient>("stage", (sp, _) =>
                new AzureOpenAIClient(chatEndpoint, sp.GetRequiredService<TokenCredential>())
                    .GetChatClient(options.ChatDeployment)
                    .AsIChatClient());
            services.AddSingleton<IStageOrderReader>(sp => new ModelOrderReader(
                sp.GetRequiredKeyedService<IChatClient>("stage"), sp.GetRequiredService<ILogger<ModelOrderReader>>()));
            services.AddSingleton<IRoomLooker>(sp => new ModelRoomLooker(sp.GetRequiredKeyedService<IChatClient>("stage")));
        }
        else
        {
            services.AddSingleton<IStageOrderReader, HeuristicOrderReader>();
            services.AddSingleton<IRoomLooker, NoLooker>();
        }

        services.AddHttpClient(nameof(ImageModelPostcardPainter), c => c.Timeout = TimeSpan.FromMinutes(3));
        services.AddSingleton<IPostcardPainter>(sp => options.ImageEndpoint is null
            ? new NoPainter()
            : new ImageModelPostcardPainter(sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(ImageModelPostcardPainter)), sp.GetRequiredService<TokenCredential>(), options));

        // image analysis is not offered in every Content Safety region (not in Germany West Central):
        // Stage:PostcardSafetyEndpoint points the postcard check at a resource that has it
        var safety = configuration["Stage:PostcardSafetyEndpoint"] is { Length: > 0 } imageSafety ? imageSafety : configuration["ContentSafety:Endpoint"];
        services.AddSingleton<IPostcardCheck>(sp => string.IsNullOrWhiteSpace(safety)
            ? new UncheckedPostcards()
            : new ContentSafetyPostcardCheck(new Uri(safety), sp.GetRequiredService<TokenCredential>()));

        services.AddSingleton<StageIntake>();
        services.AddSingleton<PhotoQueue>();
        services.AddSingleton<RoomPhotoProcessor>();
        services.AddHostedService<PhotoWorker>();
        return services;
    }

    private static StageOptions Bind(IConfiguration configuration) =>
        configuration.GetSection(StageOptions.SectionName).Get<StageOptions>() ?? new StageOptions();

    /// <summary>The managed identity in Azure; az login (pinned to the tenant) locally.</summary>
    private static TokenCredential CredentialFor(StageOptions options) =>
        options.ManagedIdentityClientId is { Length: > 0 } clientId
            ? new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(clientId))
            : new DefaultAzureCredential(new DefaultAzureCredentialOptions { TenantId = options.TenantId, ExcludeManagedIdentityCredential = true });

    private sealed class NoLooker : IRoomLooker
    {
        public Task<RoomLook?> LookAsync(byte[] jpeg, CancellationToken cancellationToken = default) => Task.FromResult<RoomLook?>(null);
    }

    private sealed class NoPainter : IPostcardPainter
    {
        public Task<byte[]?> PaintAsync(byte[] image, CancellationToken cancellationToken = default) => Task.FromResult<byte[]?>(null);
    }
}
