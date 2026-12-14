module Mutannot.IntegrationTests.OnlyNewOrUpdatedTests

open System
open System.IO
open Xunit
open Mutannot
open Mutannot.Annotations
open Mutannot.IntegrationTests.ScratchFixtures
open Mutannot.IntegrationTests.TestSupport
open Fli

// `run --only-new-or-updated-since <base branch>` narrows mutation testing to the
// ShouldCatch patches a branch adds or changes relative to a base branch, so a PR
// pipeline can check just the mutations it touches without running the whole suite.
// These tests build real scratch projects and commit them into the scratch
// repository, so a base actually exists to diff against; they lean on a
// deliberately *surviving* mutation (one the test does not catch, which would make
// a full `run` exit 3) to prove that filtering really skipped or kept a mutation
// rather than the run merely happening to pass.

// The library under test: two independent functions so a patch can mutate one
// without the test covering the other, giving us a surviving mutant on demand.
let private calcSource =
    "namespace Calc;\n"
    + "public static class Calc\n"
    + "{\n"
    + "    public static int Add(int x, int y) => x + y;\n"
    + "    public static int Sub(int x, int y) => x - y;\n"
    + "}\n"

// A patch that flips `Add`'s operator. The tests below assert on `Add`, so this
// mutant is caught (killed).
let private mutateAdd =
    diff
        "Calc/Calc.cs"
        "@@ -2,4 +2,4 @@"
        [ " public static class Calc"
          " {"
          "-    public static int Add(int x, int y) => x + y;"
          "+    public static int Add(int x, int y) => x - y;"
          "     public static int Sub(int x, int y) => x - y;" ]

// A patch that flips `Sub`'s operator. The tests only assert on `Add`, so this
// mutant goes undetected (survives), which is what lets us tell "this mutation was
// run" apart from "the run passed".
let private mutateSub =
    diff
        "Calc/Calc.cs"
        "@@ -3,4 +3,4 @@"
        [ " {"
          "     public static int Add(int x, int y) => x + y;"
          "-    public static int Sub(int x, int y) => x - y;"
          "+    public static int Sub(int x, int y) => x + y;"
          " }" ]

// A C# test class carrying one ShouldCatch patch, formatted so the raw string
// literal reflection reads matches, patch-for-patch, what extractPatches scans out
// of the file (see PatchValidator.newOrUpdatedPatches) -- the closing `"""` sits at
// column 0, exactly as the other run tests write it.
let private testClass (className: string) (methodName: string) (patch: string) =
    "using Mutannot.Annotations;\n"
    + "using Xunit;\n"
    + "namespace CalcTests;\n"
    + $"public class {className}\n"
    + "{\n"
    + "    "
    + csharpShouldCatch patch
    + "\n"
    + "    [Fact]\n"
    + $"    public void {methodName}() => Assert.Equal(5, Calc.Calc.Add(2, 3));\n"
    + "}\n"

let private runGit (dir: string) (args: string list) =
    cli {
        Exec "git"
        Arguments args
        WorkingDirectory dir
    }
    |> Command.execute
    |> Output.throwIfErrored
    |> ignore

// Stages everything and commits it under a fixed identity, so these tests don't
// depend on the machine's global git config having a user configured (it may not,
// e.g. in the Nix sandbox).
let private commit (dir: string) (message: string) =
    runGit dir [ "add"; "-A" ]

    runGit
        dir
        [ "-c"
          "user.email=test@example.com"
          "-c"
          "user.name=Test"
          "-c"
          "commit.gpgsign=false"
          "commit"
          "-m"
          message ]

// Commits the base files just written as the base to diff against, then branches
// off onto a feature branch whose later commits are what
// `--only-new-or-updated-since base` sees.
let private markBaseAndStartFeature (dir: string) =
    commit dir "base"
    runGit dir [ "branch"; "-M"; "base" ]
    runGit dir [ "checkout"; "-b"; "feature" ]

// Writes the shared Calc library and an xunit v2 test project into `scratch`,
// returning (libDir, testDir, testProjectPath). The test project globs *.cs
// implicitly, so a test can add or edit .cs files without touching the .csproj --
// keeping the .csproj out of the diff the feature inspects.
let private scaffold (scratch: string) =
    let libDir = Path.Combine(scratch, "Calc")
    let testDir = Path.Combine(scratch, "Calc.Tests")
    Directory.CreateDirectory libDir |> ignore
    Directory.CreateDirectory testDir |> ignore

    File.WriteAllText(Path.Combine(libDir, "Calc.cs"), calcSource)
    File.WriteAllText(Path.Combine(libDir, "Calc.csproj"), sdkProject [ "<Nullable>enable</Nullable>" ] [])

    File.WriteAllText(
        Path.Combine(testDir, "Calc.Tests.csproj"),
        xunitV2TestProject
            [ "<IsPackable>false</IsPackable>"
              "<Nullable>enable</Nullable>"
              "<ImplicitUsings>enable</ImplicitUsings>" ]
            []
            [ "../Calc/Calc.csproj" ]
    )

    libDir, testDir, Path.Combine(testDir, "Calc.Tests.csproj")

[<Fact>]
[<ShouldCatch("""
--- a/Mutannot/Runner.fs
+++ b/Mutannot/Runner.fs
@@ -425,7 +425,7 @@
             |> List.filter (fun mutation ->
                 match maybeAllowedPatches with
                 | None -> true
-                | Some allowedPatches -> Set.contains mutation.Patch allowedPatches)
+                | Some allowedPatches -> true)

         // The MtpXunitV3 control runs use `dotnet run --no-build`, so the original
         // must first be built with the MTP runner entry point. Do it once, up front,
""")>]
[<ShouldCatch("""
--- a/Mutannot/Runner.fs
+++ b/Mutannot/Runner.fs
@@ -632,7 +632,7 @@
 
     // Runs the mutations found in the test project. Returns the process exit code.
     let internal run projectPath validateOnly maybeFilter (maybeAllowedPatches: Set<string> option) jobs =
-        if maybeAllowedPatches |> Option.exists Set.isEmpty then
+        if maybeAllowedPatches |> Option.forall Set.isEmpty then
             // Exit early, so that we don't do an unnecessary build
             Console.ForegroundColor <- ConsoleColor.Green
             printf "Success: No new or updated mutations\n"
""")>]
let ``run --only-new-or-updated-since runs a newly added mutation and skips an unchanged one`` () =
    withScratch (fun scratch ->
        let _, testDir, testProject = scaffold scratch

        // Base: a surviving mutation (mutates Sub, which no test catches). A full
        // `run` would exit 3 because of it -- so if the feature keeps it, we'll see
        // that.
        File.WriteAllText(Path.Combine(testDir, "OldTests.cs"), testClass "OldTests" "OldPasses" mutateSub)
        markBaseAndStartFeature scratch

        // Feature: add a new test file with a killed mutation (mutates Add, which its
        // test catches). Only this file appears in the diff against base.
        File.WriteAllText(Path.Combine(testDir, "NewTests.cs"), testClass "NewTests" "NewKilled" mutateAdd)
        commit scratch "add new mutation"

        // Only the new mutation is run: it is killed, and the pre-existing surviving
        // mutation is skipped because its file didn't change, so the run succeeds.
        let scopedExit =
            Program.main [| "run"; testProject; "--only-new-or-updated-since"; "base" |]

        Assert.Equal(0, scopedExit)

        // Without the flag every mutation runs, including the surviving one, so the
        // run fails (exit 3). This is what proves the scoped run above actually
        // skipped it rather than passing for some unrelated reason.
        let fullExit = Program.main [| "run"; testProject |]
        Assert.Equal(3, fullExit))

[<Fact>]
let ``run --only-new-or-updated-since reruns an updated mutation, not its base version`` () =
    withScratch (fun scratch ->
        let _, testDir, testProject = scaffold scratch

        let testFile = Path.Combine(testDir, "Tests.cs")

        // Base: a mutation that its test catches (mutates Add), so on base this
        // mutation is killed.
        File.WriteAllText(testFile, testClass "Tests" "AddTest" mutateAdd)
        markBaseAndStartFeature scratch

        // Feature: update the same mutation to a surviving one (now mutates Sub,
        // which the test doesn't catch).
        File.WriteAllText(testFile, testClass "Tests" "AddTest" mutateSub)
        commit scratch "update mutation"

        // The updated (surviving) patch is what gets run, so the run fails (exit 3).
        // Had it run the base (killed) patch, or filtered the change out entirely,
        // the run would have exited 0 -- so exit 3 confirms the updated patch, and
        // only it, was run.
        let scopedExit =
            Program.main [| "run"; testProject; "--only-new-or-updated-since"; "base" |]

        Assert.Equal(3, scopedExit))

[<Fact>]
[<ShouldCatch("""
--- a/Mutannot/Git.fs
+++ b/Mutannot/Git.fs
@@ -134,7 +134,7 @@
                 // or `<name> missing`.
                 match Int32.TryParse(readLine ()) with
                 | true, size ->
-                    let content = Array.zeroCreate<byte> (size + 1)
+                    let content = Array.zeroCreate<byte> size
                     output.ReadExactly content
                     Some(relativePath, Encoding.UTF8.GetString(content, 0, size))
                 | false, _ -> None)
""")>]
let ``run --only-new-or-updated-since skips the unchanged mutations of files the branch changed`` () =
    withScratch (fun scratch ->
        let _, testDir, testProject = scaffold scratch

        // Base: two test files with the same surviving mutation, so running either of
        // them would make the run exit 3.
        let firstFile = Path.Combine(testDir, "FirstTests.cs")
        let secondFile = Path.Combine(testDir, "SecondTests.cs")
        File.WriteAllText(firstFile, testClass "FirstTests" "FirstPasses" mutateSub)
        File.WriteAllText(secondFile, testClass "SecondTests" "SecondPasses" mutateSub)
        markBaseAndStartFeature scratch

        // Feature: edit both files, but leave their mutations alone.
        File.AppendAllText(firstFile, "// edited\n")
        File.AppendAllText(secondFile, "// edited\n")
        commit scratch "edit around mutations"

        let scopedExit =
            Program.main [| "run"; testProject; "--only-new-or-updated-since"; "base" |]

        Assert.Equal(0, scopedExit))

[<Fact>]
[<ShouldCatch("""
--- a/Mutannot/Git.fs
+++ b/Mutannot/Git.fs
@@ -92,7 +92,6 @@
             .Split('\000', StringSplitOptions.RemoveEmptyEntries)
         // A modified-then-deleted file still shows in the diff but no longer exists
         // on disk, so it carries no working-tree patches; drop it.
-        |> Array.filter (fun relativePath -> File.Exists(Path.Combine(gitRoot, relativePath)))
         |> Array.toList

     // The contents of each of `relativePaths` as committed at `baseBranch`, keyed by
""")>]
let ``run --only-new-or-updated-since drops a source file the feature deleted`` () =
    withScratch (fun scratch ->
        let libDir, testDir, testProject = scaffold scratch

        // Base: an extra source file (matching the *.cs filter) that exists only to be
        // removed on the feature. A deletion still shows up in the diff against base
        // even though the file no longer exists on disk.
        let doomed = Path.Combine(libDir, "Doomed.cs")

        File.WriteAllText(
            doomed,
            "namespace Calc;\npublic static class Doomed { public static int Id(int x) => x; }\n"
        )

        markBaseAndStartFeature scratch

        // Feature: add a new killed mutation and delete the base-only source file. The
        // deleted file appears in the diff but is dropped rather than read off disk --
        // reading it would throw FileNotFoundException (see PatchValidator, which
        // File.ReadAllTexts every changed path). Without that drop the run below would
        // blow up instead of exiting 0.
        File.WriteAllText(Path.Combine(testDir, "NewTests.cs"), testClass "NewTests" "NewKilled" mutateAdd)
        File.Delete doomed
        commit scratch "add mutation and delete file"

        // The deletion is skipped, the remaining new mutation is killed, so the run
        // succeeds.
        let scopedExit =
            Program.main [| "run"; testProject; "--only-new-or-updated-since"; "base" |]

        Assert.Equal(0, scopedExit))

[<Fact>]
[<ShouldCatch("""
--- a/Mutannot/Runner.fs
+++ b/Mutannot/Runner.fs
@@ -632,7 +632,7 @@
 
     // Runs the mutations found in the test project. Returns the process exit code.
     let internal run projectPath validateOnly maybeFilter (maybeAllowedPatches: Set<string> option) jobs =
-        if maybeAllowedPatches |> Option.exists Set.isEmpty then
+        if false then
             // Exit early, so that we don't do an unnecessary build
             Console.ForegroundColor <- ConsoleColor.Green
             printf "Success: No new or updated mutations\n"
             Console.ResetColor()
""")>]
let ``run --only-new-or-updated-since builds nothing when the branch touches no mutation`` () =
    withScratch (fun scratch ->
        let libDir, testDir, testProject = scaffold scratch

        // Base: a surviving mutation, so the project genuinely has something to run --
        // a run that reaches the mutations would exit 3.
        File.WriteAllText(Path.Combine(testDir, "OldTests.cs"), testClass "OldTests" "OldPasses" mutateSub)
        markBaseAndStartFeature scratch

        // Feature: an ordinary source edit that declares no ShouldCatch patch, which is
        // the common PR case. The file shows up in the diff against base, but yields no
        // new or updated patch.
        let extraFunction = "    public static int Neg(int x) => -x;\n}\n"
        File.WriteAllText(Path.Combine(libDir, "Calc.cs"), calcSource.Replace("}\n", extraFunction))
        commit scratch "unrelated source edit"

        let scopedExit =
            Program.main [| "run"; testProject; "--only-new-or-updated-since"; "base" |]

        Assert.Equal(0, scopedExit)

        // Nothing was compiled: with no mutation to run, the run must return before
        // paying for a build. The scratch projects are never built by the scaffolding,
        // so the absence of an obj directory is exactly the absence of that build.
        Assert.False(Directory.Exists(Path.Combine(testDir, "obj")))
        Assert.False(Directory.Exists(Path.Combine(libDir, "obj"))))

[<Fact>]
[<ShouldCatch("""
--- a/Mutannot/Git.fs
+++ b/Mutannot/Git.fs
@@ -82,7 +82,7 @@
     let changedSourceFiles (gitRoot: string) (baseBranch: string) =
         (cli {
             Exec "git"
-            Arguments [ "diff"; "--name-only"; "-z"; baseBranch; "--"; "*.cs"; "*.fs" ]
+            Arguments [ "diff"; "--name-only"; baseBranch; "--"; "*.cs"; "*.fs" ]
             WorkingDirectory gitRoot
             Encoding(UTF8Encoding false)
          }
""")>]
let ``run --only-new-or-updated-since runs the mutations of files with non-ASCII characters in their names`` () =
    withScratch (fun scratch ->
        let _, testDir, testProject = scaffold scratch

        markBaseAndStartFeature scratch

        // Feature: add a test file with a surviving mutation, so running it makes the
        // run exit 3.
        File.WriteAllText(Path.Combine(testDir, "GrüßeTests.cs"), testClass "GruesseTests" "GruessePasses" mutateSub)
        commit scratch "add mutation in a file with a non-ASCII name"

        let scopedExit =
            Program.main [| "run"; testProject; "--only-new-or-updated-since"; "base" |]

        Assert.Equal(3, scopedExit))
