module Mutannot.IntegrationTests.GitTests

open System.IO
open Fli
open Xunit
open Mutannot
open Mutannot.Annotations
open Mutannot.IntegrationTests.ScratchFixtures
open Mutannot.IntegrationTests.TestSupport

[<Fact>]
[<ShouldCatch("""
--- a/Mutannot/Git.fs
+++ b/Mutannot/Git.fs
@@ -68,7 +68,7 @@
          |> Output.throwIfErrored
          |> Output.toText)
             .Split('\000', StringSplitOptions.RemoveEmptyEntries)
-        |> Array.map (fun relativePath -> Path.GetFullPath(Path.Combine(directory, relativePath)))
+        |> Array.map (fun relativePath -> Path.GetFullPath(relativePath))
         |> Array.filter File.Exists
         |> Array.toList

""")>]
let ``sourceFiles returns absolute paths for untracked files, recursing into subdirectories`` () =
    withScratch (fun scratch ->
        Directory.CreateDirectory(Path.Combine(scratch, "Nested")) |> ignore
        File.WriteAllText(Path.Combine(scratch, "Foo.cs"), "public class Foo {}\n")
        File.WriteAllText(Path.Combine(scratch, "Nested", "Bar.fs"), "module Bar\n")

        let result = Git.sourceFiles scratch

        Assert.Contains(Path.GetFullPath(Path.Combine(scratch, "Foo.cs")), result)
        Assert.Contains(Path.GetFullPath(Path.Combine(scratch, "Nested", "Bar.fs")), result))

[<Fact>]
[<ShouldCatch("""
--- a/Mutannot/Git.fs
+++ b/Mutannot/Git.fs
@@ -56,10 +56,7 @@
                   "-z"
                   "--cached"
                   "--others"
-                  "--exclude-standard"
-                  "--"
-                  "*.cs"
-                  "*.fs" ]
+                  "--exclude-standard" ]

             WorkingDirectory directory
             Encoding(UTF8Encoding false)
""")>]
let ``sourceFiles ignores files that are not C# or F#`` () =
    withScratch (fun scratch ->
        File.WriteAllText(Path.Combine(scratch, "Keep.cs"), "public class Keep {}\n")
        File.WriteAllText(Path.Combine(scratch, "Skip.txt"), "not source\n")
        File.WriteAllText(Path.Combine(scratch, "Data.json"), "{}\n")

        let result = Git.sourceFiles scratch

        Assert.Contains(Path.GetFullPath(Path.Combine(scratch, "Keep.cs")), result)
        Assert.DoesNotContain(Path.GetFullPath(Path.Combine(scratch, "Skip.txt")), result)
        Assert.DoesNotContain(Path.GetFullPath(Path.Combine(scratch, "Data.json")), result))

[<Fact>]
[<ShouldCatch("""
--- a/Mutannot/Git.fs
+++ b/Mutannot/Git.fs
@@ -56,7 +56,6 @@
                   "-z"
                   "--cached"
                   "--others"
-                  "--exclude-standard"
                   "--"
                   "*.cs"
                   "*.fs" ]
""")>]
let ``sourceFiles excludes gitignored files`` () =
    withScratch (fun scratch ->
        // `obj/` is gitignored (see .gitignore), so its source must be skipped even
        // though it is an untracked .cs file the scan would otherwise pick up.
        Directory.CreateDirectory(Path.Combine(scratch, "obj")) |> ignore
        File.WriteAllText(Path.Combine(scratch, "Keep.cs"), "public class Keep {}\n")
        File.WriteAllText(Path.Combine(scratch, "obj", "Ignored.cs"), "public class Ignored {}\n")

        let result = Git.sourceFiles scratch

        Assert.Contains(Path.GetFullPath(Path.Combine(scratch, "Keep.cs")), result)
        Assert.DoesNotContain(Path.GetFullPath(Path.Combine(scratch, "obj", "Ignored.cs")), result))

[<Fact>]
[<ShouldCatch("""
--- a/Mutannot/Git.fs
+++ b/Mutannot/Git.fs
@@ -53,7 +53,6 @@

             Arguments
                 [ "ls-files"
-                  "-z"
                   "--cached"
                   "--others"
                   "--exclude-standard"
""")>]
let ``sourceFiles returns files with non-ASCII characters in their names`` () =
    withScratch (fun scratch ->
        File.WriteAllText(Path.Combine(scratch, "Grüße.cs"), "public class Gruesse {}\n")

        let result = Git.sourceFiles scratch

        Assert.Contains(Path.GetFullPath(Path.Combine(scratch, "Grüße.cs")), result))

[<Fact>]
let ``root returns the path of a repository with non-ASCII characters in it`` () =
    withScratch (fun scratch ->
        let repo = Path.Combine(scratch, "Grüße")
        Directory.CreateDirectory repo |> ignore

        cli {
            Exec "git"
            Arguments [ "init" ]
            WorkingDirectory repo
        }
        |> Command.execute
        |> Output.throwIfErrored
        |> ignore

        Assert.Equal(repo, Path.GetFullPath(Git.root repo)))
