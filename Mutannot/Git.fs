namespace Mutannot

open System
open System.Diagnostics
open System.IO
open System.Text
open Fli

module Git =
    // The absolute path of the working tree's root that contains `directory`. Patch
    // paths (a/..., b/...) are relative to it, so anything invoking `git apply` has
    // to resolve against and run from here.
    let root (directory: string) =
        (cli {
            Exec "git"
            Arguments [ "rev-parse"; "--show-toplevel" ]
            WorkingDirectory directory
            Encoding(UTF8Encoding false)
         }
         |> Command.execute
         |> Output.throwIfErrored
         |> Output.toText)
            .Trim()

    // Runs `git apply <extraArgs> -` from the root, with the patch on stdin. The
    // root is fixed because patch paths (a/..., b/...) are relative to it.
    let apply (gitRoot: string) (extraArgs: string list) (patch: string) =
        cli {
            Exec "git"
            Arguments([ "apply" ] @ extraArgs @ [ "-" ])
            WorkingDirectory gitRoot
            // Fli uses `WriteLine` to write to stdin, which means that the patch
            // is suffixed with `\r\n` on Windows, which `git apply` considers to
            // be part of the patch, which causes it to break.
            //
            // Inserting a newline to "terminate" the patch right before that
            // `\r\n` seems to prevent that problem.
            Input $"{patch}\n"
        }
        |> Command.execute

    // The C#/F# source files under `directory` that validate should scan, as
    // absolute paths. `--cached` lists tracked files and `--others` untracked ones,
    // so newly created files are candidates too; but `--cached` is *not* implied
    // once `--others` is given, hence both are named. `--exclude-standard` makes the
    // untracked half honor .gitignore, so ignored build output stays out. ls-files
    // reports paths relative to its working directory, so they are resolved back
    // against `directory`; and `--cached` can list a file that has been deleted from
    // disk but not yet staged as removed, so those are dropped here. `-z` keeps git
    // from quoting paths with non-ASCII characters.
    let sourceFiles (directory: string) =
        (cli {
            Exec "git"

            Arguments
                [ "ls-files"
                  "-z"
                  "--cached"
                  "--others"
                  "--exclude-standard"
                  "--"
                  "*.cs"
                  "*.fs" ]

            WorkingDirectory directory
            Encoding(UTF8Encoding false)
         }
         |> Command.execute
         |> Output.throwIfErrored
         |> Output.toText)
            .Split('\000', StringSplitOptions.RemoveEmptyEntries)
        |> Array.map (fun relativePath -> Path.GetFullPath(Path.Combine(directory, relativePath)))
        |> Array.filter File.Exists
        |> Array.toList

    // The C#/F# source files that differ between `baseBranch` and the working tree,
    // as paths relative to `gitRoot` exactly as git reports them (forward slashes,
    // repository-root-relative -- the form contentsAtBase's `base:path` also
    // expects). Both added and modified files appear; deleted files are dropped since
    // they hold no current patches to run. Used by `run --only-new-or-updated-since`
    // to look at just the files a branch touched. `-z` keeps git from quoting paths
    // with non-ASCII characters.
    let changedSourceFiles (gitRoot: string) (baseBranch: string) =
        (cli {
            Exec "git"
            Arguments [ "diff"; "--name-only"; "-z"; baseBranch; "--"; "*.cs"; "*.fs" ]
            WorkingDirectory gitRoot
            Encoding(UTF8Encoding false)
         }
         |> Command.execute
         |> Output.throwIfErrored
         |> Output.toText)
            .Split('\000', StringSplitOptions.RemoveEmptyEntries)
        // A modified-then-deleted file still shows in the diff but no longer exists
        // on disk, so it carries no working-tree patches; drop it.
        |> Array.filter (fun relativePath -> File.Exists(Path.Combine(gitRoot, relativePath)))
        |> Array.toList

    // The contents of each of `relativePaths` as committed at `baseBranch`, keyed by
    // path, read with a single `git cat-file --batch` so the base versions never have
    // to be checked out. A file that does not exist at the base (a file the branch
    // newly added) is left out, in which case all of its current patches count as new.
    let contentsAtBase (gitRoot: string) (baseBranch: string) (relativePaths: string list) =
        let startInfo =
            ProcessStartInfo(
                "git",
                WorkingDirectory = gitRoot,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            )

        startInfo.ArgumentList.Add "cat-file"
        startInfo.ArgumentList.Add "--batch=%(objectsize)"

        use git = Process.Start startInfo
        let input = git.StandardInput.BaseStream
        let output = git.StandardOutput.BaseStream

        let readLine () =
            let bytes = ResizeArray<byte>()
            let mutable next = output.ReadByte()

            while next <> -1 && next <> int '\n' do
                bytes.Add(byte next)
                next <- output.ReadByte()

            Encoding.UTF8.GetString(bytes.ToArray())

        let contents =
            relativePaths
            |> List.choose (fun relativePath ->
                input.Write(Encoding.UTF8.GetBytes $"{baseBranch}:{relativePath}\n")
                input.Flush()

                // Either the file's size in bytes, followed by its contents and a LF,
                // or `<name> missing`.
                match Int32.TryParse(readLine ()) with
                | true, size ->
                    let content = Array.zeroCreate<byte> (size + 1)
                    output.ReadExactly content
                    Some(relativePath, Encoding.UTF8.GetString(content, 0, size))
                | false, _ -> None)
            |> Map.ofList

        input.Close()
        git.WaitForExit()
        contents
