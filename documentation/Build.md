# Building
You just want to use the app? Then simply [download the appropriate setup for your operating system](https://github.com/MindWorkAI/AI-Studio/wiki/Installing-AI-Studio). This chapter is intended for developers who want to modify and customize the code.

## Prefaces regarding Linux development systems
Unfortunately, we have to provide a note regarding development on Linux systems. MindWork AI Studio consists of a Rust and a .NET part. Compiling the .NET code works smoothly on all operating systems. However, this is not the case for our Rust part. More specifically, it is not the Rust code itself that is problematic, but rather the Tauri framework on which we base our work. Tauri has certain dependencies that depend on the operating system. The specific dependencies vary between different Linux distributions and between versions of distributions.

Therefore, we cannot provide a static list here that is valid for all Linux systems. Unfortunately, the situation is even more complex: Tauri requires dependencies that are not available in current Linux distributions because they already include newer versions. **For these reasons, we currently advise against developing AI Studio on Linux.** In case you still want to try, you will need a lot of patience and willingness to experiment. We ask for your understanding. Thank you very much.

## Prerequisites
1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
2. [Install the Rust compiler](https://www.rust-lang.org/tools/install) in the latest stable version.
3. Meet the prerequisites for building [Tauri](https://v2.tauri.app/start/prerequisites/). Node.js is **not** required, though.
4. The core team uses [JetBrains](https://www.jetbrains.com/) [Rider](https://www.jetbrains.com/rider/) and [RustRover](https://www.jetbrains.com/rust/) for development. Both IDEs are free to use for open-source projects for non-commercial use. They are available for macOS, Linux, and Windows systems. Profiles are provided for these IDEs, so you can get started right away. However, you can also use a different IDE.
4. Clone the repository.

## One-time mandatory steps
Regardless of whether you want to build the app locally for yourself (not trusting the pre-built binaries) or test your changes before creating a PR, you have to run the following commands at least once:

1. Open a terminal.
2. Install the Tauri CLI by running `cargo install tauri-cli --version 2.12.6 --locked`.
3. Navigate to the `/app/Build` directory within the repository.
4. Run `dotnet run -- build` to build the entire app.

This is necessary because the build script and the Tauri framework assume that the .NET app is available as a so-called "sidecar." Although the sidecar is only necessary for the final release and shipping, Tauri requires it to be present during development as well.

Mind the two dashes after `dotnet run` in this and every other command of the build script. Everything after them reaches the build script unchanged. Without them, `dotnet run` takes some options for itself, such as `--arch`, instead of passing them on.

The build also downloads the PDF library Pdfium in the version which `metadata.txt` names, and downloads it again only when that version changes. `dotnet run -- build --offline` skips the download and uses the library which is already present.

## The quality gate
One command checks that what you are about to build is sound:

1. Open a terminal.
2. Navigate to the `/app/Build` directory within the repository.
3. Run `dotnet run -- verify`.

It runs the .NET tests, the trim smoke test, the Rust tests, Clippy (`cargo clippy --workspace --all-targets -- -D warnings`), and a report on the pages the model rules were written from. Every check runs, even after one of them has failed, so that a single run tells you everything that is wrong instead of the first thing.

`dotnet run -- build` runs the gate first and stops when it does not pass. For the quick loop while you are working on something, use `dotnet run -- build --skip-verify`, and let the gate run before you open a pull request. The same command runs in our GitHub workflow as the `verify` job, on every pull request which changes more than the documentation — including those without the `run-pipeline` label, because a gate which is closed exactly while nobody is looking is not a gate.

Three notes:
- The trim smoke test publishes `app/TrimSmokeTest` trimmed, exactly like the app, and reads and writes the JSON of chats, settings, Visual Briefing projects, backups, model answers, and every other type AI Studio reads or writes. Debug builds and the tests are not trimmed, so only a published build shows when the trimmer removed code which System.Text.Json needs; AI Studio can then neither load nor save that data. A new kind of file or model answer needs nothing there: `JsonRoots` in `app/TrimSmokeTest` finds every type through the context of the options it is read or written with. The smoke test also lets the Mathematics tools compute a few expressions, since AngouriMath is trimmed, too; see `MathematicsChecks` there.
- The Rust half of the gate needs the .NET sidecar (see "One-time mandatory steps" above). While that file is missing, the gate skips the Rust tests and Clippy and says so rather than failing, because the command which produces the sidecar is `dotnet run -- build` itself.
- `dotnet run -- verify-models` reports how long ago somebody last read the pages behind the model rules, and names everything older than six months. It is a report and never a failure: a page nobody has looked at for a while is not a page which changed. Everything else about the model rules — whether two rules claim the same names, whether every family names a page and a day, whether every pattern is written the way model names arrive — is checked by the test project, and therefore by `dotnet test`.

## Build AI Studio from source
In order to build MindWork AI Studio from source instead of using the pre-built binaries, follow these steps:
1. Ensure you have met all the prerequisites.
2. Open a terminal.
3. Navigate to the `/app/Build` directory within the repository.
4. To build the current version, run `dotnet run -- build` to build the entire app.
    - This will build the app for the current operating system and CPU architecture (x64, or ARM64).
    - The final setup program will be located in `runtime/target/release` afterward.

## Run the app locally with all your changes
Do you want to test your changes before creating a PR? Follow these steps:
1. Ensure you have met all the prerequisites.
2. At least once, you have to run the `dotnet run -- build` command (see above, "One-time mandatory steps"). This is necessary because the Tauri framework checks whether the .NET app as so-called "sidecar" is available. Although the sidecar is only necessary for the final release and shipping, Tauri requires it to be present during development.
3. Open a terminal.
4. Navigate to the `runtime` directory within the repository, e.g. `cd repos/mindwork-ai-studio/runtime`.
5. Run `cargo tauri dev --no-watch`.
6. Now you have to wait until the Rust code is compiled. Afterward, the Tauri runtime will be started and the app window will appear. This may take a while, especially the first time you run it.
7. Open another terminal or tab.
8. Navigate to the `app/MindWork AI Studio` directory within the repository.
9. Execute the command `dotnet run`.
10. After compiling the .NET code, the app will finally start inside the Tauri runtime window.

You can now test your changes. To stop the application:  
- Close the Tauri window (GUI).  
- Press ``Ctrl+C`` in the terminal where the app is running.  
- Stop the process via your IDE’s run/debug controls.

## Test builds of pull requests
When a pull request carries the `run-pipeline` label, our GitHub workflow builds the app for every platform and attaches the installers to the workflow run. Whether these test builds are signed depends on where the branch of the pull request lives:

- **Branches in this repository:** The macOS and Windows builds wait until a maintainer approves them in the `PR-Signing` environment. Afterward, they are signed — and notarized for macOS — just like a release, so testers install them without any workaround.
- **Branches in forks:** GitHub never hands secrets to workflows of forks, so these builds stay unsigned. On macOS, testers have to allow the app once in the system settings under Privacy & Security; Windows shows its SmartScreen warning.

When a maintainer wants signed test builds for their own work, they push the branch to this repository instead of their fork. Pushes to `main` only check that every platform still builds; they are neither signed nor uploaded.

Changes which touch only the documentation, such as the README or the files in `documentation/`, start no build at all: neither in a pull request, not even with the `run-pipeline` label, nor after the merge into `main`. The workflow lists these files under `paths-ignore`. Release tags always build.

## Build the Flatpak locally
Neither macOS nor Windows can build a Flatpak, and on Linux it takes the right Flatpak tools and runtimes. The build script therefore builds the Flatpak and its Pandoc plugin in Docker, with the container image of the CI of our [Flatpak repository](https://github.com/MindWorkAI/Flatpak), the same way a release does. All you need is Docker which allows privileged containers, such as Docker Desktop, OrbStack, or Docker on Linux. Podman has not been tested.

1. Open a terminal.
2. Navigate to the `/app/Build` directory within the repository.
3. Run `dotnet run -- flatpak --output <folder>`, e.g., `dotnet run -- flatpak --output ~/Downloads/flatpak`. The folder has to lie outside the repository; the command creates it when it does not exist.

Here, the two dashes after `dotnet run` matter in particular: without them, `dotnet run` takes the option `--arch` for itself and builds the build script for another platform instead of passing the option on.

The command asks which state of AI Studio goes into the Flatpak. You may also choose it right away:

- `--source main` builds `main` of this repository, to simulate a pre-release.
- `--pr <number>` builds a pull request, e.g., `--pr 1219`, to test its changes early. Pull requests from forks work as well.
- `--source local` builds your local checkout with all its uncommitted changes, to test your work before there is a pull request. It takes the files git knows plus your new files which no ignore rule covers, and it changes nothing in your repository.

The Flatpak repository always comes from its `main` branch. Before the build starts, the command fixes every commit and names it, together with the container image.

At the end, the output folder holds `MindWork AI Studio_<arch>.flatpak` and `MindWork AI Studio Plugin Pandoc_<arch>.flatpak`, the same bundles our Flatpak workflow produces. Copy them to a Linux machine, e.g., a virtual machine, and install them there with `flatpak install --bundle <file>`, the app first.

Some notes:
- **Architecture:** The Flatpak is built for the architecture of the Docker host. `--arch x86_64` or `--arch aarch64` chooses the other one, which needs an emulation such as Rosetta, available in OrbStack and in Docker Desktop on Apple silicon, and takes considerably longer. On a Mac with Apple silicon, for example, `dotnet run -- flatpak --output ~/Downloads/flatpak --arch x86_64` builds the Flatpak for x86_64.
- **Duration and disk space:** Every build downloads the SDKs and runtimes anew, several gigabytes, before it builds the Tauri CLI, the Rust runtime, and the .NET app. On a fast machine, a build takes between half an hour and 45 minutes, depending on the connection; under an emulation, it takes about twice as long. While the build runs, the container and its volume need about 15 GB of free space. The container image needs about 6 GB more, once for each architecture you build for.
- **Firewalls:** The container fetches from GitHub (`github.com`, `ghcr.io`, `*.githubusercontent.com`), Flathub (`flathub.org`), PyPI, crates.io, and NuGet. A firewall on your machine, such as Little Snitch, may have to allow these connections for the processes of Docker.
- **Cleaning up:** The command removes its container and volume at the end, also after a failure or when you press Ctrl+C. Pressing Ctrl+C a second time quits at once and prints the commands which remove what is left. A build which ends otherwise, e.g., because the terminal was closed, leaves both behind; the next build names them. The container image stays, so that the next build does not download it again.
- **Differences from a release:** The script `app/Build/Flatpak/build-in-container.sh` prepares the Flatpak repository the way the job `sync_flatpak_repo` of our GitHub workflow does for a release. Whoever changes one of them changes the other one as well. On purpose, the script leaves out the tag of AI Studio, which flatpak-builder would check against the commit, and the check of the release entry in the metainfo, which only the release command writes.

## Create a release
In order to create a release:
1. To create a new release, you need to be a maintainer of the repository—see step 8.
2. Make sure there's a changelog file for the version you want to create in the `/app/MindWork AI Studio/wwwroot/changelog` directory. Name the file `vX.Y.Z.md` and include all release changes—your updates and any others included in this version. Keep its first line, the placeholder which the previous release created, such as `# v26.11.2, build 261 (2026-11-xx xx:xx UTC)`; when you rename the file for another version, change the version in that line as well. The release fills in the build time and refuses to start when the line names another version or build.
3. After you have created the changelog file, you must commit the changes to the repository.
4. To prepare a new release, open a terminal, go to `/app/Build` and run `dotnet run -- release --action <ACTION>`, where `<ACTION>` raises one part of the version, which reads year.month.release: `build` raises the release (26.11.1 becomes 26.11.2), `month` the month (26.12.1), and `year` the year (27.1.1). When a month passed without a release, set the version directly instead, e.g., `dotnet run -- release --version 27.2.1`.
5. Now wait until all process steps have been completed. Among other things, the version number will be incremented, the build time written into the header of the new changelog, the changelog registered, and the version numbers of central dependencies updated, etc.
6. The actual release will be built by our GitHub Workflow. For this to work, you need to create a PR with your changes.
7. Your proposed changes will be reviewed and merged.
8. Once the PR is merged, a member of the maintainers team will create & push an appropriate git tag in the format `vX.Y.Z`.
9. The GitHub Workflow will then build the release, sign it for macOS and Windows, and upload it to the [release page](https://github.com/MindWorkAI/AI-Studio/releases/latest). Every job which needs the secrets of the `Release-Signing` environment waits for a maintainer's approval: syncing the Flatpak repository, building the app, collecting the Flatpak artifacts, and publishing the release.
10. Building the release including virus scanning takes some time. Please be patient.

### Rebuild the current pre-release

If a pre-release must be rebuilt without changing its version, open a terminal in `/app/Build` and run:

```bash
dotnet run -- rebuild-release
```

The command keeps the current version, increments the build number, refreshes the release time and related changelog metadata, reserves the following build number for the next changelog, and performs the same two builds as the regular `release` command. Use `--offline` to skip downloads and rely on locally available build dependencies.
