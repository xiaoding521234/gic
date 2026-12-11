using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var root = args[0];
var view = Path.Combine(root, "Assets/_Scripts/Battle/View");
var tests = Path.Combine(root, "tools/tests/unit-video");
var original = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(view, "UnitView.cs")));
var videoFiles = new[] { "UnitView.VideoPlayback.cs", "UnitView.VideoResources.cs", "ResidentVideoBudget.cs", "ActionRtPool.cs", "IdleClipPrewarmPool.cs", "VideoStartupMetrics.cs" };
var buildingFiles = new[] { "UnitView.Building.cs", "BuildingMotion.cs", "BuildingAssemblyView.cs", "BuildingConstructionVisual.cs",
    "BuildingFractureView.cs", "BuildingSiteVfx.cs", "BuildingFoley.cs", "BannerChestView.cs", "BattleDaylight.cs" };
foreach (var file in videoFiles.Concat(buildingFiles).Concat(new[] { "UnitView.cs", "UnitView.FrostBurst.cs",
    "BattlePlayer.cs", "BattlePlayer.DirectMovement.cs", "BattleBoard.cs", "BattleHud.cs", "BattleHud.SkillInput.cs",
    "BattleHud.Deck.cs", "BattleHud.DealAnimation.cs", "BattleDeckArt.cs", "BattleHud.HandCards.cs", "BattleHud.DeployPreview.cs",
    "../../UI/Screen/Battle/BattleScreen.cs" }))
{
    var errors = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(view, file))).GetDiagnostics()
        .Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    if (errors.Length > 0) throw new Exception(file + ": " + string.Join("\n", errors.Select(d => d.ToString())));
}
var fields = new[] {
    "_spriteVisible", "_videoVisible", "_surfaceClip", "_surfaceScaleComp", "_surfaceOffset", "_surfacePacked",
    "_deathDissolve", "_baseDisc", "_baseDiscOutline",
    "_avatarRenderer", "_faceLeft", "_avatarSpriteFlip", "_avatarSpriteFlipBaseScale", "_avatarVideoFlip",
    "_avatarVideoFlipBaseScale", "_avatarVideoFlipBasePosition",
    "\u8df3\u52a8\u5e45\u5ea6", "\u8df3\u52a8\u89d2\u901f\u5ea6", "\u653b\u51fb\u7a81\u8fdb\u8ddd\u79bb", "\u653b\u51fb\u503e\u659c\u89d2\u5ea6"
};
var methods = new[] { "ApplyVideoQuadSurface", "SetFacing", "ApplyFacing", "EnablePaperdollAction", "PlayPaperdollAttack",
    "AdvancePaperdollAttack", "CancelPaperdollAttack", "ResetPaperdollAttackPose", "UpdatePaperdollAction", "ApplyPaperdollPose",
    "SetCorpseVisual", "BeginDeathDissolve", "ResetMotionForDeath" };
var members = original.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
    .Single(c => c.Identifier.ValueText == "UnitView").Members;
var selected = members.OfType<FieldDeclarationSyntax>()
    .Where(f => f.Declaration.Variables.Any(v => fields.Contains(v.Identifier.ValueText)
        || v.Identifier.ValueText.StartsWith("_paperdoll", StringComparison.Ordinal))).Select(f => f.ToString())
    .Concat(members.OfType<PropertyDeclarationSyntax>().Where(p => p.Identifier.ValueText == "IsCorpse"
        || p.Identifier.ValueText == "HoldDeathPose").Select(p => p.ToString()))
    .Concat(methods.Select(name => members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name).ToString()))
    .Concat(new[] { members.OfType<EventFieldDeclarationSyntax>().Single(e => e.Declaration.Variables.Any(v => v.Identifier.ValueText == "Destroyed")).ToString() });
var production = "using System; using System.Collections.Generic; using UnityEngine; using UnityEngine.Video; "
    + "namespace GIC.Battle { public partial class UnitView : MonoBehaviour { " + string.Join("\n", selected) + " } }";
var shared = new[] { production }.Concat(videoFiles
    .Select(path => File.ReadAllText(Path.Combine(view, path)))).ToArray();
var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
    .Select(path => MetadataReference.CreateFromFile(path)).ToArray();
var sources = shared.Concat(new[] { File.ReadAllText(Path.Combine(tests, "FakeUnity.cs")), File.ReadAllText(Path.Combine(tests, "PlaybackChecks.cs")) });
var result = Compile(sources, references);
using (var memory = new MemoryStream())
{
    var emitted = result.Emit(memory);
    if (!emitted.Success) throw new Exception(string.Join("\n", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
    var assembly = Assembly.Load(memory.ToArray());
    try { assembly.GetType("GIC.Battle.UnitView").GetMethod("RunChecks").Invoke(null, null); }
    catch (TargetInvocationException e) { throw e.InnerException ?? e; }
}

if (args.Length > 1)
{
    var engineReferences = references.Concat(new[] { "UnityEngine.CoreModule.dll", "UnityEngine.VideoModule.dll", "UnityEngine.dll",
        "UnityEngine.AudioModule.dll", "UnityEngine.JSONSerializeModule.dll", "UnityEngine.PhysicsModule.dll" }
        .Select(path => MetadataReference.CreateFromFile(Path.Combine(args[1], path))));
    var hudMethods = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(view, "BattleHud.cs"))).GetRoot()
        .DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m.Identifier.ValueText == "BeginSkillVideoWarmup"
            || m.Identifier.ValueText == "EndSkillVideoWarmup").ToArray();
    if (hudMethods.Length != 2) throw new Exception("Missing HUD video prediction hooks");
    var hud = "using System; using UnityEngine; namespace GIC.Battle { public partial class BattleHud { "
        + string.Join("\n", hudMethods.Select(m => m.ToString())) + " } }";
    var completeView = shared.Skip(1).Concat(buildingFiles.Select(path => File.ReadAllText(Path.Combine(view, path)))).Concat(new[] {
        File.ReadAllText(Path.Combine(view, "UnitView.cs")),
        File.ReadAllText(Path.Combine(view, "UnitView.Standee.cs")),
        File.ReadAllText(Path.Combine(view, "UnitView.FrostBurst.cs")),
        File.ReadAllText(Path.Combine(tests, "UnitViewDependencies.cs")), hud
    });
    var fullErrors = Compile(completeView, engineReferences).GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    if (fullErrors.Length > 0) throw new Exception(string.Join("\n", fullErrors.Select(d => d.ToString())));
    Console.WriteLine("PASS: UnitView, standee, articulated buildings, and HUD prediction hook API compilation (game dependencies stubbed; not a full project build)");
}

CSharpCompilation Compile(System.Collections.Generic.IEnumerable<string> code, System.Collections.Generic.IEnumerable<MetadataReference> refs)
    => CSharpCompilation.Create("VideoChecks" + Guid.NewGuid().ToString("N"), code.Select(s => CSharpSyntaxTree.ParseText(s)), refs,
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
