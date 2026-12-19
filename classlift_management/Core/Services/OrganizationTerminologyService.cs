using Core.Models;
using Core.R2;
using Core.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;
using System.Text.Json;

namespace Core.Services
{
    public sealed class OrganizationTerminologyService
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
        private readonly R2StorageService _storageService;
        private readonly IServiceProvider _serviceProvider;
        private readonly ConcurrentDictionary<string, CacheEntry> _cache = new();

        public OrganizationTerminologyService(
            R2StorageService storageService,
            IServiceProvider serviceProvider)
        {
            _storageService = storageService;
            _serviceProvider = serviceProvider;
        }

        public async Task<OrganizationTerminology> GetAsync(string databaseName)
        {
            if (_cache.TryGetValue(databaseName, out var cached)
                && cached.ExpiresAt > DateTimeOffset.UtcNow)
            {
                return cached.Value;
            }

            var terminology = new OrganizationTerminology();
            // Resolve the tenant DbContext only after TenantResolutionMiddleware
            // has populated CurrentTenant and its connection string.
            var dbContext = _serviceProvider.GetRequiredService<AppDbContext>();
            var storedSettings = await dbContext.OrganizationSettings
                .AsNoTracking()
                .SingleOrDefaultAsync(settings => settings.OrganizationSettingsId == 1);
            if (storedSettings is not null)
            {
                terminology = ToTerminology(storedSettings);
                Cache( databaseName, terminology);
                return terminology;
            }

            string? json = null;
            try
            {
                json = await _storageService.GetTextAsync(GetObjectKey(databaseName));
            }
            catch
            {
                // Branding storage should never prevent the application from loading.
            }

            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    terminology = JsonSerializer.Deserialize<OrganizationTerminology>(json)
                        ?? terminology;
                }
                catch (JsonException)
                {
                    // Keep the safe defaults if a stored setting is malformed.
                }
            }

            var now = DateTime.UtcNow;
            dbContext.OrganizationSettings.Add(FromTerminology(terminology, now));
            await dbContext.SaveChangesAsync();

            Cache(databaseName, terminology);
            return terminology;
        }

        public async Task SaveAsync(
            string databaseName,
            OrganizationTerminology terminology)
        {
            var dbContext = _serviceProvider.GetRequiredService<AppDbContext>();
            var settings = await dbContext.OrganizationSettings
                .SingleOrDefaultAsync(item => item.OrganizationSettingsId == 1);
            var now = DateTime.UtcNow;
            if (settings is null)
            {
                dbContext.OrganizationSettings.Add(FromTerminology(terminology, now));
            }
            else
            {
                CopyToSettings(terminology, settings);
                settings.UpdatedAtUtc = now;
            }
            await dbContext.SaveChangesAsync();
            Cache(databaseName, terminology);
        }

        private void Cache(string databaseName, OrganizationTerminology terminology) =>
            _cache[databaseName] = new CacheEntry(terminology, DateTimeOffset.UtcNow.Add(CacheDuration));

        private static OrganizationTerminology ToTerminology(OrganizationSettings settings) => new()
        {
            OrganizationType = settings.OrganizationType,
            ProviderSingular = settings.ProviderSingular,
            ProviderPlural = settings.ProviderPlural,
            ParticipantSingular = settings.ParticipantSingular,
            ParticipantPlural = settings.ParticipantPlural,
            ParticipantsRequireParentSupport = settings.ParticipantsRequireParentSupport
        };

        private static OrganizationSettings FromTerminology(OrganizationTerminology terminology, DateTime now) => new()
        {
            OrganizationType = terminology.OrganizationType,
            ProviderSingular = terminology.ProviderSingular,
            ProviderPlural = terminology.ProviderPlural,
            ParticipantSingular = terminology.ParticipantSingular,
            ParticipantPlural = terminology.ParticipantPlural,
            ParticipantsRequireParentSupport = terminology.ParticipantsRequireParentSupport,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        private static void CopyToSettings(OrganizationTerminology terminology, OrganizationSettings settings)
        {
            settings.OrganizationType = terminology.OrganizationType;
            settings.ProviderSingular = terminology.ProviderSingular;
            settings.ProviderPlural = terminology.ProviderPlural;
            settings.ParticipantSingular = terminology.ParticipantSingular;
            settings.ParticipantPlural = terminology.ParticipantPlural;
            settings.ParticipantsRequireParentSupport = terminology.ParticipantsRequireParentSupport;
        }

        private static string GetObjectKey(string databaseName) =>
            $"branding/{databaseName}/terminology.json";

        private sealed record CacheEntry(
            OrganizationTerminology Value,
            DateTimeOffset ExpiresAt);
    }
}
