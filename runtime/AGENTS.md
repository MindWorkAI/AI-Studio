# AGENTS.md

These instructions cover the Rust runtime in `runtime/`. They add to the `AGENTS.md` in the repository
root, which applies here as well.

## Rust Runtime (`runtime/`)
**Entry point:** `runtime/src/main.rs`

Key modules:
- `app_window.rs` - Tauri window management, updater integration
- `update_sources.rs` - Asks the update sources one after another, see "Updates come from several sources"
- `app_access.rs` - Session cookie which lets the app window into the .NET server
- `dotnet.rs` - Launches and manages the .NET sidecar process
- `runtime_api.rs` - Axum-based HTTPS API for .NET ↔ Rust communication
- `certificate.rs` - Generates self-signed TLS certificates for secure IPC
- `secret.rs` - Secure secret storage using OS keyring (Keychain/Credential Manager)
- `clipboard.rs` - Cross-platform clipboard operations
- `file_data.rs` - Reads files for the chat, the tools, and RAG; the modules below `file_data/`:
  - `pipeline.rs` - The route `extract_data`: passes the chunks of a reader through the prompt injection filter, up to the character limit in `budget.rs`
  - `route.rs` - Finds the reader of a file from its content and its extension
  - `readers/` - One module for each kind of file, such as `pdf.rs`, `spreadsheet.rs`, and `text.rs`; a new format gets a module here and a route in `route.rs`
  - `query.rs`, `range.rs` - What the app asks for, and reading a part of a file
  - `chunk.rs`, `error.rs` - What every reader yields, and the codes of its failures
  - `outline.rs`, `search.rs`, `phrases.rs` - The outline of a file, and the search in a file
  - `formulas.rs` - The formulas behind the rows of a workbook, which come only when the app asks for them; `readers/spreadsheet/formulas.rs` finds and counts them
  - `test_support.rs` - The files and helpers the tests of these modules share
- `spreadsheet_formulas.rs` - Checks and computes the formulas of the tables which a model creates, see "Formulas come from a model"
- `mathematics/linear_algebra.rs` - Decomposes large matrices for the Mathematics tools, see "Nothing leaves `linear-algebra` unchecked"
- `image.rs` - Prepares images for AI models and for visual briefings; `image/jpeg.rs` reads JPEG images, `image/png.rs` and `image/tiff.rs` large PNG and TIFF images, and `image/file_source.rs` the files, see "Images are read piece by piece"
- `encryption.rs` - AES-256-CBC encryption for sensitive data
- `pandoc.rs` - Integration with Pandoc for document conversion
- `log.rs` - Logging infrastructure using `flexi_logger`

`image-scaling/` and `linear-algebra/`, next to `src/`, are packages of their own: one scales images row by
row, the other one finds the eigenvalues and singular values of matrices, and solves least squares. Cargo
optimizes only packages in a development build, never the code of the runtime itself, so CPU-heavy code of
ours belongs into such a package, with an entry below `[profile.dev.package]` in `Cargo.toml`. Run the tests
and Clippy with `--workspace`; otherwise, Cargo leaves out the tests of these packages.

**Every runtime API route requires the API token.** `require_api_token` in `runtime_api.rs` checks it
for all routes at once, so handlers take no `APIToken` argument. Register a new route in
`create_router`, before that call: `route_layer` protects only the routes registered before it, and
a route added afterward would be open to every process on the machine. The test
`every_route_requires_the_api_token` reads the routes from `create_router` and fails for any route
which answers without the token.

**Only the app window gets into the .NET server.** Every start makes a new UI token in `app_access.rs`.
Rust passes it to .NET as `AI_STUDIO_UI_TOKEN` through `ipc_environment` in `dotnet.rs`, and hands it to
the window as an HttpOnly session cookie before the window opens the app (`change_location_to` in
`app_window.rs`); .NET refuses every request without it. Therefore:

- Never put the token into a URL or a log line. Only a development build hands it out elsewhere:
  `startup.env` carries it to the .NET server started from Rider, together with the other secrets of the
  IPC, and the boot link in `dev-boot-link.txt` in the repository root lets another browser get the cookie.
- Keep the cookie `Lax`. A release shows `tauri://localhost` before it opens the app, and WKWebView on
  macOS withholds a `Strict` cookie on that navigation. A development build starts from the dev server
  of the Tauri CLI on `127.0.0.1`, the same site as the app, which hides the problem; start it with
  `cargo tauri dev --no-watch --no-dev-server` to see what a release sees.
- The .NET server listens on `127.0.0.1` only, and the cookie belongs to that host. Change the host in
  `APP_HOST` and in `Program.cs` together, since no test compares them. `AppAccessRuntimeAgreementTests`
  only checks that both sides use the same cookie name and environment variable.

**Only the runtime lets links leave the window.** AI Studio shows a single window, and a browser outside
it cannot show the app, since it lacks the session cookie. Therefore:

- `should_open_in_system_browser` in `app_window.rs` alone decides which address goes to the system: a
  website, another local server, or a `mailto:` or `tel:` link, but never an address of the app. The
  handlers for navigations and for new windows both ask it.
- On Linux, `open_in_system_browser` hands such an address to the desktop portal, as the Flatpak does
  anyway; the opener plugin only steps in when there is no portal. Started from an AppImage, xdg-open
  inherits the environment of the AppImage, and the browser stays closed without any error.
- The handler for new windows always denies the window. Only a window which `setup` builds itself can
  have that handler, which is why `tauri.conf.json` sets `"create": false`.
- Keep the link script of the opener plugin switched off (`open_js_links_on_click(false)`): it opens
  every link clicked while holding Shift or Ctrl in the system browser, links of the app included. The
  shell plugin has a link script as well, which cannot be switched off and opens every link with a
  target the same way.
- `link_guard.js` takes every click which would open a link somewhere else away from both scripts and
  from the page. On a link of the app, the click does nothing; on any other link, it goes on to the
  webview, whose request for a new window or a navigation reaches the runtime. Therefore, give a link
  with a target no click handler of its own: no script of the page sees its click.
- The log names only the scheme and the server of an address, never the rest, see `describe_for_log`:
  a `mailto:` link names a person, and the links of a newsletter carry a mark for each reader.
- No script of the page may open or start anything, so `capabilities/default.json` grants the opener
  and shell plugins nothing. The runtime calls both from Rust, which needs no permission, e.g., to
  start the .NET server in `dotnet.rs`.

**The right-click menu shows only in text fields and on selected text,** never on a link: its other
entries, such as going back, reloading, or opening a link in a new window, make no sense in the app.
`context_menu_guard.js` hides it everywhere else, in every frame, but only in release builds, since
development builds need the menu to open the developer tools.

**Runtime API handlers never block.** All calls of the .NET app share one HTTP/2 connection, and the
task driving it may wait on exactly the Tokio worker which a blocking handler occupies, so a single
blocking handler can hold up the whole app. Therefore:

- File and disk access, the OS keyring, waiting for a `std::sync::Mutex`, and CPU-bound work such as
  loading a tokenizer or scanning text run in `tokio::task::spawn_blocking`. Follow
  `run_qdrant_edge_request` in `qdrant_edge_database.rs`, `prepare_image` and `prepare_image_sync` in
  `image.rs`, or `sanitize_batch` in `prompt_injection/api.rs`.
- When an API offers a callback, as the file dialogs do, await the callback instead of calling the
  blocking variant; see `await_dialog` in `file_actions.rs`.
- Short, bounded work, such as a single metadata lookup or writing a log line, may stay on the worker.
- When the blocking task fails, answer with an error, never with an empty value the app could take
  for a valid answer.
- Never keep a `std::sync::MutexGuard` alive across an `.await`, not even with an explicit `drop`
  before it: the future of the handler is then no longer `Send`, and Axum refuses it. Scope the guard
  in a block instead.
- `runtime_api::test_support::assert_runtime_stays_free` tests a handler which waits for a lock. Run
  such a test with `#[tokio::test(flavor = "multi_thread", worker_threads = 1)]`.

**A handler ends when the app gives up on its request.** Once a client of `RustService` cancels a request,
e.g., because its timeout expired, hyper drops the future of the handler at its next `.await`, whatever it
was doing. Therefore:

- The default client of `RustService` gives up after 100 seconds. Keep the work of a handler well below
  that, or give its call a client of its own with a timeout that covers the work, as
  `updateInstallationHttp` does for `install_update`, which downloads the update.
- Work which has to go on after the app stopped waiting runs in `tokio::spawn`.

**Images are read piece by piece,** and only through `decode_image` in `image.rs`. A photo or a scan
may be larger than the memory of a small computer. Therefore:

- Never decode a JPEG image with the `image` crate: its decoder loads the whole file into memory before
  any limit applies. `image/jpeg.rs` uses `zune-jpeg` directly and scales a large image down while reading
  it. Take the dimensions of the source from `DecodedImage`, since it may hold fewer pixels than the file.
- `image/png.rs` and `image/tiff.rs` hand the rows of a large image to an `ImageScaler` one after another, so
  the image never has to be in memory as a whole. Return `None` for an image which does not suit that, such as
  an interlaced PNG: `decode_source` then decodes it through the `image` crate, whose limit is 512 MiB.
- Both routes have to give the same pixels, so take over the settings and formulas of the `image` crate and
  compare every kind of pixels with it in a test. Prepare the scaler with `new_scaler`: it counts the memory,
  and it refuses an image which unpacks to more than `MAX_STREAMED_BYTES`. Such an image needs little memory,
  but a small computer would still work on it when the app gives up after 100 seconds.
- Convert samples in `image-scaling`, not in `src/`: a loop over every pixel takes seconds in a development
  build otherwise.
- A `DecodedImage` holds the pixels as the file does, and `orientation` says how to turn them upright. Scale
  first and turn afterward, as `resize_to_max_edge` does: turning by 90 degrees takes up a second copy of
  the pixels, which no limit counts.
- Refuse an image before its memory is reserved. Everything a decoder holds counts against the limit in
  `ensure_decoding_memory`, not only the pixels: a progressive JPEG image, e.g., needs twice as much and
  more. The decoder for WebP cannot read a lossy image piece by piece, so there the file counts twice.
- Every route which decodes images waits for `preparation_slot` first, so that no more than two of them are
  in memory at once, no matter what for.
- Scale an image only through `image-scaling`, never with `resize`, `resize_exact`, or `imageops` of the
  `image` crate: they hold a copy of 16 bytes per pixel, as wide as the source and as high as the target,
  which no limit counts, about 500 MB for an image of 12,000 × 12,000 pixels. `image_scaling::scale`
  returns the same pixels, faster and with about 1 MB. For an extremely wide image, it needs far more than
  the pixels do, so count `working_bytes` against the limit as well.
- Hand a decoder the file as a `FileSource`, and ask `into_failure` afterward: `zune-jpeg` takes a failed read
  for the end of the file, and a photo on a lost network drive would end in gray without any error.

**Formulas come from a model,** so `spreadsheet_formulas.rs` trusts none of them. Nothing can interrupt a
computation, and the library limits neither its time nor its memory. Therefore:

- `functions.rs` lists the functions a formula may use. Add one only after you checked every point at the top
  of that file, give it an example in `tests/examples.rs` whose result you compared with LibreOffice, and add
  it to `TableFormulaFunctions` of the app as well: `FormulaRuntimeAgreementTests` compares both lists.
- Refuse a formula before anything is computed. `formula.rs` checks what it does, and `effort.rs` how much
  work and how much text it may lead to. A function with a loop of its own needs a limit there.
- Every formula gets a result or an issue, never neither: the app writes each formula together with its result.
- `ironcalc_base` is below 1.0, so read the changes of every update, minor versions included, and run the
  tests of the examples: a result which changes would change the files of the users.

**Nothing leaves `linear-algebra` unchecked.** Users rely on the numbers of the Mathematics tools, and `faer`
returns wrong eigenvectors for some matrices without any notice. Therefore:

- Call `faer` only in this package. Put every result back into its matrix, as `Pairs::check` in
  `eigenvalues.rs` and `Decomposition::of` in `singular_values.rs` do, and return a `Failure` instead of
  a result which does not fit.
- Decompose a matrix into its singular values only through `Decomposition::of`: with its default settings,
  `faer` returns wrong ones for some matrices with 128 rows and more.
- Return each number together with the most it may differ from the true one. The tests with the name
  `never_says_that_a_wrong_digit_is_right` compare these bounds with matrices whose results are known exactly,
  among them ones with equal eigenvalues and with too few eigenvectors. After a change, let them run once with
  60,000 matrices.
- Only one matrix is computed at a time, since nothing can interrupt a computation, and it takes up to 400 MB.
  The slot belongs to the blocking task, not to the handler, which ends when the app gives up.
- `faer` is below 1.0, so read the changes of every update, minor versions included, and update its notices in
  `resources/notices/THIRD_PARTY_MATHEMATICS_NOTICES.md` as well.

**The runtime writes no temporary files of its own into the temporary folder of the system,** whose memory
it would take on many Linux systems, and always in a Flatpak. The .NET app keeps its temporary files in `tmp/`
below the data directory (`TemporaryFiles`) and hands the runtime the paths, e.g., for the output of a media
job. Only tests use the temporary folder of the system, and the start log as its last resort when no other
folder is writable (`log.rs`). `TEMPORARY_DIRECTORY_NAME` in
`share_sheet.rs` names that folder, since the runtime shares only plugin archives from it.

**AI Studio restarts itself only through `own_restart.rs`.** Since Tauri 2.12.6, a restart on macOS starts
the new instance in the background, so that it takes no focus away from the app the user works in. AI
Studio restarts itself only on behalf of the user, after an update or the restore of a backup, and the
user then expects to see the app again. The new instance cannot bring its window to the front by itself:
macOS lets an app become active only when the active app allows it. Therefore:

- Call `own_restart::restart` or `own_restart::request_restart`, never `AppHandle::restart` or
  `AppHandle::request_restart` directly. Both note that AI Studio restarts itself.
- On `RunEvent::Exit`, which comes right before Tauri starts the new instance, `start_new_instance_in_front`
  lets the old instance, which is still the active app, start the new one in the foreground and ends the
  process.
- Call `own_restart::restart` outside the main thread only. On the main thread, Tauri restarts the app at
  once, without `RunEvent::Exit`, and therefore in the background.

**Updates come from several sources.** A hosting platform may block an account or an organization at any
time, so `plugins.updater.endpoints` in `tauri.conf.json` lists GitHub, our own update server
`updates.mindworkai.org`, and GitLab, in this order. `update_sources.rs` asks them one after another.
Therefore:

- The first valid answer wins, also one which says that AI Studio is up to date: GitHub stays the source
  that counts, and the others step in only when it fails, refuses, or answers with something other than an
  update manifest. A download which fails fetches the same version from the sources after the one which
  offered it.
- Every address stays in each released version for good, because an installation asks the sources of the
  version it runs. Add one only when we can keep it working for years, and never remove or reorder one
  without a plan for the versions already out there.
- The `latest.json` of each source points to the downloads of that source. The signatures are the same
  everywhere, since they cover the files, not their addresses. The build command `mirror-release` brings each
  release to both mirrors this way, see "Mirroring a release" in `app/Build/AGENTS.md`.
- `requireSignedVersion` rejects every update whose signature does not name its version, so that a
  manipulated source cannot offer an old release as a new one. Tauri CLI 2.12.6 and newer write the version
  into the signature; never lower `TAURI_CLI_VERSION` of the pipeline below that. The step "Validate
  latest.json" of the pipeline stops a release whose signatures name no version or another one. A file
  signed by hand, e.g., in an emergency without the pipeline, needs `cargo tauri signer sign --app-version`.
- Ask the sources through `update_sources.rs`, never through `app_handle.updater()`: the plugin gives up on
  the first source which answers with something other than JSON, such as the page of a proxy, and it waits
  without a time limit.
- A check may take 30 seconds at each source, but a download may stay silent for 10 minutes: proxies of
  organizations often hold back a large download until their virus scanner has checked all of it. Bound
  the check with `UpdaterBuilder::timeout`, which the plugin does not hand on to the download, and never
  put a short read timeout into `configure_client`, whose settings apply to the download as well. The app
  waits for the installation without a time limit, since giving up would end the download as well. For a
  check, it waits 95 seconds, enough for three sources: the test `the_app_waits_until_every_source_had_its_time`
  fails when a further source needs a longer wait, which `RustService.CheckForUpdate` then has to grant.

**The setup for Windows waits for files in use.** NSIS tries to replace a file only once. When the file is
still in use, the setup stops with a message, which an automatic update often shows behind all other windows,
so users only see that AI Studio does not come back. Tauri's setup closes the main program, but it knows
nothing about the .NET server, and Windows may keep a program file locked for a moment after its process has
ended. `packaging/windows/installer-hooks.nsh` therefore ends a leftover server and waits up to one minute
until the files are free. Afterward, it moves the server and PDFium aside, so that the setup creates them anew:
the setup copies them late, when somebody may already use them again, and a file which is still mapped into
memory passes the check, although NSIS cannot overwrite it. Thousands of users depend on this setup, and only a
test on Windows shows what a hook really does. Therefore:

- The hook must cost no time when no file is in use, and it must always come to an end.
- Whatever goes wrong in the hook, the setup must go on as it would without the hook. An aborted setup must not
  leave AI Studio without a file: `.onInstFailed` moves back what the setup did not create anew.
- Whatever program the runtime starts from the installation folder, and whatever library it loads from there,
  belongs into the hook as well. The test `the_windows_setup_waits_for_the_dotnet_server` only compares it with
  `externalBin`.
- Never start PowerShell or another program in a hook. In other projects, the setup then hung forever, or it did
  not find the process, because the setup is a 32-bit program.
- The hook uses the macro `CheckIfAppIsRunning` and the plugin `nsis_tauri_utils` of the Tauri CLI. When you
  raise `TAURI_CLI_VERSION`, check that both still take the same parameters.

**Every build uses the Rust toolchain of `metadata.txt`.** Line 6 names it for the pipeline, the cloud
sessions, and, since MindWorkAI/Flatpak#41, the Flatpak as well, which installs that toolchain instead of
the extension `org.freedesktop.Sdk.Extension.rust-stable` of Flathub, which lagged behind by several
versions. Therefore:

- `rust-version` below `[workspace.package]` in `Cargo.toml` names the minor version of line 6, such as
  `1.100`, for all packages of the workspace. Clippy refuses every API of the standard library which is newer
  (`incompatible_msrv`).
- Raise both together when you upgrade Rust. The build script writes line 6 from the local `rustc` but
  leaves `rust-version` alone. Never raise `rust-version` above line 6: Cargo then refuses the toolchain
  of line 6, and the pipeline and the Flatpak fail.
- Never silence `incompatible_msrv`. When the code needs a newer API, upgrade Rust first.

## IPC Communication Flow
1. Rust runtime starts and generates TLS certificate
2. Rust starts internal HTTPS API on random port
3. Rust launches .NET sidecar, passing: API port, certificate fingerprint, API token, secret key, UI token
4. .NET reads environment variables and establishes secure HTTPS connection to Rust
5. .NET requests an app port from Rust, starts Blazor Server on 127.0.0.1 at that port
6. Rust hands the session cookie to the Tauri webview and points it to 127.0.0.1:app_port
7. Bi-directional communication: .NET ↔ Rust via HTTPS API
