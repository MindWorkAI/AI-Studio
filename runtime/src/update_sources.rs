//! Looks for updates at several sources, one after another.
//!
//! A hosting platform may block an account or an organization at any time, and a network may block a
//! single host. AI Studio therefore asks the sources of `tauri.conf.json` in their order and takes the
//! first valid answer. The updater plugin could walk the list by itself, but it gives up on the first
//! source which answers with something other than JSON, such as the page of a proxy, and it waits as
//! long as a source keeps the connection open without answering.

use std::fmt::{self, Display, Formatter};
use std::future::Future;
use std::time::Duration;
use log::{error, info, warn};
use tauri::{AppHandle, Url};
use tauri_plugin_updater::{Update, UpdaterExt};

/// How long a check may take at one update source, from the connection to the end of its answer.
///
/// The answer is a small manifest, so a source which takes longer hangs, and the next one is asked.
const CHECK_TIMEOUT: Duration = Duration::from_secs(30);

/// How long AI Studio waits for the connection to an update source, for a check and a download alike.
const CONNECT_TIMEOUT: Duration = Duration::from_secs(10);

/// How long a download may stay silent before it fails and the next source is asked.
///
/// Proxies of organizations often hold back a large download until their virus scanner has checked
/// all of it, and only then send its first byte. The timeout applies to each read, not to the whole
/// transfer, so a large update still arrives over a slow connection.
const DOWNLOAD_READ_TIMEOUT: Duration = Duration::from_secs(10 * 60);

/// A place where AI Studio looks for updates.
#[derive(Clone)]
pub struct UpdateSource(Url);

impl Display for UpdateSource {
    fn fmt(&self, formatter: &mut Formatter<'_>) -> fmt::Result {
        // The address holds placeholders such as {{target}}, so its host names the source best:
        formatter.write_str(self.0.host_str().unwrap_or("an unknown host"))
    }
}

/// An update and the source which offers it.
#[derive(Clone)]
pub struct FoundUpdate<T> {
    /// The position of the source in the configuration.
    pub source_index: usize,

    /// The update the source offers.
    pub update: T,
}

/// What the update sources answered.
pub enum SourcesAnswer<T> {
    /// A source offers an update.
    Found(FoundUpdate<T>),

    /// The source at this position reports that AI Studio is up to date.
    UpToDate { source_index: usize },

    /// No source gave a valid answer.
    AllFailed,
}

/// Asks the sources in their order, beginning at `start`, and stops at the first one which gives a
/// valid answer.
///
/// A source which reports that AI Studio is up to date ends the search as well: the order of the
/// sources decides, not the highest version. Every failure, whatever its kind, leads to the next
/// source.
pub async fn ask_in_order<S, T, E, F, Fut>(sources: &[S], start: usize, mut check: F) -> SourcesAnswer<T>
where
    S: Clone + Display,
    E: Display,
    F: FnMut(S) -> Fut,
    Fut: Future<Output = Result<Option<T>, E>>,
{
    for (source_index, source) in sources.iter().enumerate().skip(start) {
        match check(source.clone()).await {
            Ok(Some(update)) => {
                info!(Source = "Updater"; "The update source {source} offers an update.");
                return SourcesAnswer::Found(FoundUpdate { source_index, update });
            },

            Ok(None) => {
                info!(Source = "Updater"; "The update source {source} reports that the app is up to date.");
                return SourcesAnswer::UpToDate { source_index };
            },

            Err(error) => warn!(Source = "Updater"; "The update source {source} failed: {error}"),
        }
    }

    SourcesAnswer::AllFailed
}

/// Asks the sources after the one which offered `failed` for the same version, so that a download
/// which failed at one source can come from another.
///
/// The user agreed to this very version, so a source which offers another one, or none, leads to the
/// next source as well.
pub async fn ask_for_same_version<S, T, E, F, Fut>(
    sources: &[S],
    failed: &FoundUpdate<T>,
    version_of: impl Fn(&T) -> &str,
    mut check: F,
) -> Option<FoundUpdate<T>>
where
    S: Clone + Display,
    E: Display,
    F: FnMut(S) -> Fut,
    Fut: Future<Output = Result<Option<T>, E>>,
{
    let version = version_of(&failed.update);
    let mut start = failed.source_index + 1;
    loop {
        match ask_in_order(sources, start, &mut check).await {
            SourcesAnswer::Found(found) if version_of(&found.update) == version => return Some(found),
            SourcesAnswer::Found(found) => {
                info!(Source = "Updater"; "The update source {} offers another version than {version}.", sources[found.source_index]);
                start = found.source_index + 1;
            },

            SourcesAnswer::UpToDate { source_index } => start = source_index + 1,
            SourcesAnswer::AllFailed => return None,
        }
    }
}

/// Reads the update sources from the configuration of the updater plugin, in their order.
pub fn configured_sources(app_handle: &AppHandle) -> Vec<UpdateSource> {
    let Some(updater_config) = app_handle.config().plugins.0.get("updater") else {
        error!(Source = "Updater"; "The configuration names no update sources.");
        return Vec::new();
    };

    match serde_json::from_value::<tauri_plugin_updater::Config>(updater_config.clone()) {
        Ok(config) => config.endpoints.into_iter().map(UpdateSource).collect(),
        Err(error) => {
            error!(Source = "Updater"; "Failed to read the update sources from the configuration: {error}");
            Vec::new()
        },
    }
}

/// Asks the update sources in their order whether a new version exists, see `ask_in_order`.
pub async fn check_sources(app_handle: &AppHandle, sources: &[UpdateSource]) -> SourcesAnswer<Update> {
    ask_in_order(sources, 0, |source| check_source(app_handle, source)).await
}

/// Looks for the version of `failed` at the sources after the one which offered it, see
/// `ask_for_same_version`.
pub async fn find_same_version_elsewhere(app_handle: &AppHandle, failed: &FoundUpdate<Update>) -> Option<FoundUpdate<Update>> {
    let sources = configured_sources(app_handle);
    ask_for_same_version(&sources, failed, |update| update.version.as_str(), |source| check_source(app_handle, source)).await
}

/// Asks a single update source whether a new version exists.
///
/// The timeout of the builder bounds the check alone, since the plugin does not hand it on to the
/// download. The settings of the client apply to the download as well, so a short read timeout there
/// would break the download through a proxy which scans it.
async fn check_source(app_handle: &AppHandle, source: UpdateSource) -> Result<Option<Update>, tauri_plugin_updater::Error> {
    app_handle
        .updater_builder()
        .endpoints(vec![source.0])?
        .timeout(CHECK_TIMEOUT)
        .configure_client(|client| client.connect_timeout(CONNECT_TIMEOUT).read_timeout(DOWNLOAD_READ_TIMEOUT))
        .build()?
        .check()
        .await
}

#[cfg(test)]
mod tests {
    use super::*;
    use futures::future::{ready, Ready};

    /// What a fake source answers: the version it offers, none when the app is up to date, or an error.
    type FakeAnswer = Result<Option<&'static str>, &'static str>;

    /// Answers like the given sources would, and notes which sources were asked.
    fn fake_sources<'a>(
        answers: &'a [(&'static str, FakeAnswer)],
        asked: &'a mut Vec<&'static str>,
    ) -> impl FnMut(&'static str) -> Ready<FakeAnswer> + 'a {
        move |source| {
            asked.push(source);
            let answer = answers.iter().find(|(name, _)| *name == source).map(|(_, answer)| *answer);
            ready(answer.expect("every source of a test needs an answer"))
        }
    }

    /// The names of the fake sources, in their order.
    fn names(answers: &[(&'static str, FakeAnswer)]) -> Vec<&'static str> {
        answers.iter().map(|(name, _)| *name).collect()
    }

    #[tokio::test]
    async fn the_first_source_which_offers_an_update_wins() {
        let answers = [("github", Ok(Some("2.0.0"))), ("own server", Ok(Some("3.0.0")))];
        let mut asked = Vec::new();

        let answer = ask_in_order(&names(&answers), 0, fake_sources(&answers, &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::Found(FoundUpdate { source_index: 0, update: "2.0.0" })));
        assert_eq!(asked, ["github"]);
    }

    #[tokio::test]
    async fn a_failed_source_leads_to_the_next_one() {
        let answers = [("github", Err("404")), ("own server", Err("timeout")), ("gitlab", Ok(Some("3.0.0")))];
        let mut asked = Vec::new();

        let answer = ask_in_order(&names(&answers), 0, fake_sources(&answers, &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::Found(FoundUpdate { source_index: 2, update: "3.0.0" })));
        assert_eq!(asked, ["github", "own server", "gitlab"]);
    }

    #[tokio::test]
    async fn a_source_without_an_update_ends_the_search() {
        let answers = [("github", Ok(None)), ("own server", Ok(Some("3.0.0")))];
        let mut asked = Vec::new();

        let answer = ask_in_order(&names(&answers), 0, fake_sources(&answers, &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::UpToDate { source_index: 0 }));
        assert_eq!(asked, ["github"]);
    }

    #[tokio::test]
    async fn the_search_fails_when_every_source_fails() {
        let answers = [("github", Err("404")), ("gitlab", Err("not JSON"))];
        let mut asked = Vec::new();

        let answer = ask_in_order(&names(&answers), 0, fake_sources(&answers, &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::AllFailed));
        assert_eq!(asked, ["github", "gitlab"]);
    }

    #[tokio::test]
    async fn the_search_fails_without_sources() {
        let mut asked = Vec::new();

        let answer = ask_in_order(&[], 0, fake_sources(&[], &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::AllFailed));
        assert!(asked.is_empty());
    }

    #[tokio::test]
    async fn the_search_skips_the_sources_before_its_start() {
        let answers = [("github", Ok(Some("2.0.0"))), ("own server", Ok(Some("2.0.0")))];
        let mut asked = Vec::new();

        let answer = ask_in_order(&names(&answers), 1, fake_sources(&answers, &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::Found(FoundUpdate { source_index: 1, update: "2.0.0" })));
        assert_eq!(asked, ["own server"]);
    }

    #[tokio::test]
    async fn a_failed_download_takes_the_same_version_from_a_later_source() {
        let answers = [
            ("github", Ok(Some("2.0.0"))),
            ("own server", Ok(Some("1.5.0"))),
            ("mirror without update", Ok(None)),
            ("broken mirror", Err("404")),
            ("gitlab", Ok(Some("2.0.0"))),
        ];
        let failed = FoundUpdate { source_index: 0, update: "2.0.0" };
        let mut asked = Vec::new();

        let found = ask_for_same_version(&names(&answers), &failed, |version| *version, fake_sources(&answers, &mut asked)).await;

        assert!(matches!(found, Some(FoundUpdate { source_index: 4, update: "2.0.0" })));
        assert_eq!(asked, ["own server", "mirror without update", "broken mirror", "gitlab"]);
    }

    #[tokio::test]
    async fn a_failed_download_finds_nothing_when_no_later_source_offers_the_same_version() {
        let answers = [("github", Ok(Some("2.0.0"))), ("own server", Ok(Some("2.0.0"))), ("gitlab", Ok(Some("1.5.0")))];
        let failed = FoundUpdate { source_index: 1, update: "2.0.0" };
        let mut asked = Vec::new();

        let found = ask_for_same_version(&names(&answers), &failed, |version| *version, fake_sources(&answers, &mut asked)).await;

        assert!(found.is_none());
        assert_eq!(asked, ["gitlab"]);
    }

    #[test]
    fn a_source_is_named_by_its_host() {
        let url = Url::parse("https://updates.example.org/api/v1/updates/stable/{{target}}/{{arch}}/{{current_version}}").unwrap();
        assert_eq!(UpdateSource(url).to_string(), "updates.example.org");
    }

    #[test]
    fn the_configuration_requires_signed_versions_and_names_the_sources_in_their_order() {
        let tauri_config: serde_json::Value = serde_json::from_str(include_str!("../tauri.conf.json")).unwrap();
        let updater_config: tauri_plugin_updater::Config = serde_json::from_value(tauri_config["plugins"]["updater"].clone()).unwrap();
        let sources: Vec<String> = updater_config.endpoints.into_iter().map(|url| UpdateSource(url).to_string()).collect();

        assert!(updater_config.require_signed_version);
        assert_eq!(sources, ["github.com", "updates.mindworkai.org", "gitlab.com"]);
    }

    #[test]
    fn the_app_waits_until_every_source_had_its_time() {
        // RustService.CheckForUpdate of the .NET app waits this long for the answer of the runtime:
        const APP_WAITS_FOR_CHECK: Duration = Duration::from_secs(95);

        let tauri_config: serde_json::Value = serde_json::from_str(include_str!("../tauri.conf.json")).unwrap();
        let updater_config: tauri_plugin_updater::Config = serde_json::from_value(tauri_config["plugins"]["updater"].clone()).unwrap();
        let longest_check = CHECK_TIMEOUT * u32::try_from(updater_config.endpoints.len()).unwrap();

        assert!(
            longest_check < APP_WAITS_FOR_CHECK,
            "The app gives up before the last source had its time. Raise the timeout in RustService.CheckForUpdate along with this test.",
        );
    }
}