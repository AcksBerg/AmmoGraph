using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using Range = SemanticVersioning.Range;
using Version = SemanticVersioning.Version;

namespace AmmoGraph.Client.Tests
{
    // Test only. Install in the disposable server used for the changed-data check.
    public record FixtureMetadata : IModMetadata
    {
        public string ModGuid { get; init; } = "com.acksberg.ammograph.client.phase1.fixture";
        public string Name { get; init; } = "AmmoGraph.Client Phase 1 data fixture";
        public string Author { get; init; } = "AmmoGraph contributors";
        public List<string> Contributors { get; init; }
        public Version Version { get; init; } = new Version("0.1.0");
        public Range SptVersion { get; init; } = new Range(">=4.1.6 <4.2.0");
        public bool HasPrepatcher { get; init; }
        public List<string> Incompatibilities { get; init; }
        public Dictionary<string, Range> ModDependencies { get; init; }
        public string Url { get; init; }
        public string License { get; init; } = "MIT";
    }

    [Injectable(InjectionType.Singleton, OnLoadOrder.PostLoad + 1)]
    public sealed class ChangeLoadedBallisticData : IOnLoad
    {
        readonly TemplateTable templates;
        readonly GlobalTable globals;

        public ChangeLoadedBallisticData(TemplateTable templates, GlobalTable globals)
        {
            this.templates = templates;
            this.globals = globals;
        }

        public Task OnLoadAsync(CancellationToken cancellationToken)
        {
            templates.Items[new MongoId("58864a4f2459770fcc257101")].Properties.Damage = 63;
            templates.Items[new MongoId("5aa7e373e5b5b000137b76f0")].Properties.ArmorClass = 4;
            globals.Configuration.ArmorMaterials[ArmorMaterial.ArmoredSteel].Destructibility = 1.05;
            if (Environment.GetEnvironmentVariable("AMMOGRAPH_EDITOR_FIXTURE") == "1")
                templates.Items[new MongoId("5ab8dced86f774646209ec87")].Properties.BlocksArmorVest = false;
            return Task.CompletedTask;
        }
    }
}
