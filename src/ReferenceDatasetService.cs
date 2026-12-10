using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace AmmoGraph.Client
{
    public enum ReferenceStatus
    {
        Offline, Loading, Ready, InterfaceMissing, Incompatible, ServerStarting, SessionUnavailable, InvalidData, TransportFailure
    }

    public sealed class ReferenceState
    {
        public ReferenceStatus Status { get; }
        public string RequestedLanguage { get; }
        public ReferenceCatalog Catalog { get; }
        internal string Diagnostic { get; }

        internal ReferenceState(ReferenceStatus status, string language = null, ReferenceCatalog catalog = null, string diagnostic = null)
        {
            Status = status;
            RequestedLanguage = language;
            Catalog = catalog;
            Diagnostic = diagnostic;
        }
    }

    public sealed class ReferenceCatalog
    {
        readonly Dictionary<string, ReferenceAmmo> variants, cartridges;
        public ReferenceDataset Data { get; }

        internal ReferenceCatalog(ReferenceDataset data)
        {
            Data = data;
            variants = data.Ammunition.ToDictionary(item => item.VariantId, StringComparer.Ordinal);
            cartridges = data.Ammunition.Where(item => item.Variant != "pellet")
                .ToDictionary(item => item.TemplateId, StringComparer.Ordinal);
        }

        public ReferenceAmmo FindVariant(string variantId) =>
            variantId != null && variants.TryGetValue(variantId, out var item) ? item : null;
        public ReferenceAmmo FindCartridge(string templateId) =>
            templateId != null && cartridges.TryGetValue(templateId, out var item) ? item : null;

        internal static IReadOnlyList<string> DifferingAmmoFields(ReferenceAmmo reference, string caliber, int projectiles,
            double damage, double penetration, double speed, double armorDamage)
        {
            var differences = new List<string>();
            if (!string.Equals(reference.CaliberId.Split(':')[0], caliber, StringComparison.Ordinal))
                differences.Add("Caliber");
            if (reference.ProjectileCount.HasValue && reference.ProjectileCount.Value != projectiles)
                differences.Add("ProjectileCount");
            var effective = new Dictionary<string, double>
            {
                ["Damage"] = reference.Variant == "load" ? damage * projectiles : damage,
                ["PenetrationPower"] = penetration,
                ["InitialSpeed"] = speed,
                ["ArmorDamage"] = armorDamage
            };
            foreach (var field in effective)
            {
                if (reference.Values.TryGetValue(field.Key, out var value) && value.HasValue &&
                    Math.Abs(value.Value - field.Value) > 0.0001)
                    differences.Add(field.Key);
            }
            return differences.AsReadOnly();
        }
    }

    internal interface IReferenceTransport
    {
        Task<ReferenceResponse> Fetch(string language, string tag, CancellationToken cancellation);
    }

    internal sealed class ReferenceResponse
    {
        internal readonly int Status;
        internal readonly string Tag, Body;

        internal ReferenceResponse(int status, string tag = null, string body = null)
        {
            Status = status;
            Tag = tag;
            Body = body;
        }
    }

    internal sealed class ReferenceDatasetService
    {
        internal const int SupportedMajor = 1;
        internal const int MaximumResponseBytes = 8 * 1024 * 1024;
        internal static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(3);
        readonly IReferenceTransport transport;
        readonly SemaphoreSlim pending = new SemaphoreSlim(1);
        readonly Dictionary<string, CachedLocale> cache = new Dictionary<string, CachedLocale>(StringComparer.Ordinal);
        readonly Func<DateTimeOffset> clock;

        internal ReferenceDatasetService(IReferenceTransport transport, Func<DateTimeOffset> clock = null)
        {
            this.transport = transport;
            this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        }

        internal async Task<ReferenceState> Load(string language, bool force, CancellationToken cancellation)
        {
            language = ClientText.LanguageCode(language);
            await pending.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                cache.TryGetValue(language, out var existing);
                if (!force && existing != null && clock() - existing.CheckedAt < RefreshInterval)
                    return new ReferenceState(ReferenceStatus.Ready, language, existing.Catalog);

                // Transport and JSON parsing never occupy a Unity update slice.
                return await Task.Run(async () =>
                {
                    var response = await transport.Fetch(language, existing?.Tag, cancellation).ConfigureAwait(false);
                    cancellation.ThrowIfCancellationRequested();
                    if (response.Status == 304 && existing != null && response.Tag == existing.Tag)
                    {
                        existing.CheckedAt = clock();
                        return new ReferenceState(ReferenceStatus.Ready, language, existing.Catalog);
                    }
                    if (response.Status != 200)
                    {
                        if (existing != null)
                            existing.CheckedAt = DateTimeOffset.MinValue;
                        return new ReferenceState(StatusFor(response.Status), language, diagnostic: "HTTP " + response.Status);
                    }

                    var dataset = ClientJson.Read<ReferenceDataset>(response.Body ?? "", 32, cancellation);
                    if (dataset != null && dataset.InterfaceMajor > 0 && dataset.InterfaceMajor != SupportedMajor)
                    {
                        cache.Remove(language);
                        return new ReferenceState(ReferenceStatus.Incompatible, language);
                    }
                    Validate(dataset, response.Tag, language);
                    cancellation.ThrowIfCancellationRequested();
                    var catalog = new ReferenceCatalog(dataset);
                    cancellation.ThrowIfCancellationRequested();
                    // The tag is the revision for this interface and effective locale. A changed
                    // tag replaces that locale atomically, and no stale value is published on errors.
                    if (cache.Count >= 6 && existing == null)
                        cache.Remove(cache.OrderBy(pair => pair.Value.CheckedAt).First().Key);
                    cache[language] = new CachedLocale(catalog, response.Tag, clock());
                    return new ReferenceState(ReferenceStatus.Ready, language, catalog);
                }, cancellation).ConfigureAwait(false);
            }
            catch (Exception error) when (error is JsonException || error is InvalidDataException)
            {
                cancellation.ThrowIfCancellationRequested();
                cache.Remove(language);
                return new ReferenceState(ReferenceStatus.InvalidData, language, diagnostic: error.GetType().Name + " " + error.Message);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
            {
                cancellation.ThrowIfCancellationRequested();
                cache.Remove(language);
                return new ReferenceState(ReferenceStatus.TransportFailure, language, diagnostic: "Request timed out");
            }
            catch (Exception error) when (error is IOException || error is System.Net.Http.HttpRequestException)
            {
                cancellation.ThrowIfCancellationRequested();
                cache.Remove(language);
                var cause = error.GetBaseException();
                return new ReferenceState(ReferenceStatus.TransportFailure, language, diagnostic: cause.GetType().Name + " " + cause.Message);
            }
            finally
            {
                pending.Release();
            }
        }

        static ReferenceStatus StatusFor(int code)
        {
            switch (code)
            {
                case 401: case 403: return ReferenceStatus.SessionUnavailable;
                case 404: return ReferenceStatus.InterfaceMissing;
                case 426: return ReferenceStatus.Incompatible;
                case 503: return ReferenceStatus.ServerStarting;
                case 304: return ReferenceStatus.InvalidData;
                default: return ReferenceStatus.TransportFailure;
            }
        }

        static void Validate(ReferenceDataset data, string tag, string requested)
        {
            if (data == null || data.InterfaceMajor != SupportedMajor || data.InterfaceMinor < 0 ||
                string.IsNullOrWhiteSpace(data.ServerVersion) || string.IsNullOrWhiteSpace(data.MinimumSptVersion) ||
                !HexId(data.Revision, 64) || tag != "\"" + data.Revision + "\"" ||
                data.Languages == null || data.Metrics == null || data.Ammunition == null || data.Armor == null ||
                data.Carriers == null || data.Defaults?.CaliberNames == null || data.Defaults.ExcludedCalibers == null ||
                data.Defaults.ExcludedTemplateIds == null || data.Defaults.ExcludedNameMarkers == null || data.Text == null)
                throw Invalid();
            if (data.Languages.Any(language => language == null || string.IsNullOrWhiteSpace(language.Id) || string.IsNullOrWhiteSpace(language.Name)) ||
                !Unique(data.Languages.Select(language => language.Id)) ||
                !data.Languages.Any(language => language.Id == data.Language) ||
                (data.Languages.Any(language => language.Id == requested) ? data.Language != requested : data.Language != "en"))
                throw Invalid();
            if (data.Metrics.Any(metric => metric == null || string.IsNullOrWhiteSpace(metric.Id) ||
                string.IsNullOrWhiteSpace(metric.Label) || metric.BetterDirection < -1 || metric.BetterDirection > 1 ||
                (metric.Representation != "number" && metric.Representation != "referenceStk")) ||
                !Unique(data.Metrics.Select(metric => metric.Id)))
                throw Invalid();
            var numeric = new HashSet<string>(data.Metrics.Where(metric => metric.Representation == "number").Select(metric => metric.Id));
            var stk = new HashSet<string>(data.Metrics.Where(metric => metric.Representation == "referenceStk").Select(metric => metric.Id));
            if (numeric.Count == 0 || data.Ammunition.Any(ammo => !ValidAmmo(ammo, numeric, stk)) ||
                !Unique(data.Ammunition.Select(ammo => ammo.VariantId)) ||
                !Unique(data.Ammunition.Where(ammo => ammo.Variant != "pellet").Select(ammo => ammo.TemplateId)) ||
                data.Armor.Any(part => part == null || !HexId(part.TemplateId, 24) || string.IsNullOrWhiteSpace(part.Name) ||
                    part.ArmorClass < 1 || part.BodyColliders == null || part.PlateColliders == null) ||
                !Unique(data.Armor.Select(part => part.TemplateId)) ||
                data.Carriers.Any(carrier => carrier == null || !HexId(carrier.TemplateId, 24) || string.IsNullOrWhiteSpace(carrier.Name) ||
                    carrier.Slots == null || carrier.Slots.Any(slot => slot == null || string.IsNullOrWhiteSpace(slot.Id) || slot.AllowedPartIds == null) ||
                    !Unique(carrier.Slots.Select(slot => slot.Id))) || !Unique(data.Carriers.Select(carrier => carrier.TemplateId)))
                throw Invalid();
        }

        static bool ValidAmmo(ReferenceAmmo ammo, HashSet<string> numeric, HashSet<string> stk)
        {
            return ammo != null && HexId(ammo.TemplateId, 24) &&
                (ammo.Variant == "pellet" || ammo.Variant == "load" || ammo.Variant == "cartridge") &&
                ammo.VariantId == ammo.TemplateId + (ammo.Variant == "pellet" ? ":pellet" : "") &&
                !string.IsNullOrWhiteSpace(ammo.Name) && !string.IsNullOrWhiteSpace(ammo.CaliberId) &&
                !string.IsNullOrWhiteSpace(ammo.Caliber) && ammo.Values != null && ammo.Values.Count == numeric.Count &&
                ammo.Values.All(pair => numeric.Contains(pair.Key) && (!pair.Value.HasValue ||
                    !(double.IsNaN(pair.Value.Value) || double.IsInfinity(pair.Value.Value)))) &&
                ammo.ReferenceShotsToKill != null && ammo.ReferenceShotsToKill.Count == stk.Count &&
                ammo.ReferenceShotsToKill.All(pair => stk.Contains(pair.Key) && ValidStk(pair.Value));
        }

        static bool ValidStk(ReferenceStk result)
        {
            if (result == null) return false;
            switch (result.State)
            {
                case "success": return result.Shots >= 1 && result.Shots <= 100 && result.SuccessfulRuns >= 8 && result.SuccessfulRuns <= 10;
                case "capped": return !result.Shots.HasValue && result.SuccessfulRuns >= 0 && result.SuccessfulRuns < 8;
                case "failed": return !result.Shots.HasValue && result.SuccessfulRuns == 0;
                case "missing": return !result.Shots.HasValue && !result.SuccessfulRuns.HasValue;
                default: return false;
            }
        }

        static bool HexId(string text, int length) => text != null && text.Length == length && text.All(Uri.IsHexDigit);
        static bool Unique(IEnumerable<string> values) => !(values.GroupBy(value => value, StringComparer.Ordinal).Any(group => group.Skip(1).Any()));
        static InvalidDataException Invalid() => new InvalidDataException("Malformed AmmoGraph reference dataset");

        sealed class CachedLocale
        {
            internal readonly ReferenceCatalog Catalog;
            internal readonly string Tag;
            internal DateTimeOffset CheckedAt;

            internal CachedLocale(ReferenceCatalog catalog, string tag, DateTimeOffset checkedAt)
            {
                Catalog = catalog;
                Tag = tag;
                CheckedAt = checkedAt;
            }
        }
    }
}
