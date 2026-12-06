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

/// How long AI Studio waits for the connection to an update source.
const CONNECT_TIMEOUT: Duration = Duration::from_secs(10);

/// How long an update source may stay silent while it sends its answer or a download.
///
/// The timeout applies to each read, not to the whole transfer, so a large update still arrives over
/// a slow connection.
const READ_TIMEOUT: Duration = Duration::from_secs(30);

/// A place where AI Studio looks for updates.
#[derive(Clone)]
pub struct UpdateSource(Url);

impl Display for UpdateSource {
    fn fmt(&self, formatter: &mut Formatter<'_>) -> fmt::Result {
        // The address holds placeholders such as {{target}}, so its host names the source best:
        formatter.write_str(self.0.host_str().unwrap_or("an unknown host"))
    }
}

/// What the update sources answered.
pub enum SourcesAnswer<T> {
    /// A source offers this update.
    Found(T),

    /// A source reports that AI Studio is up to date.
    UpToDate,

    /// No source gave a valid answer.
    AllFailed,
}

/// Asks the sources in their order and stops at the first one which gives a valid answer.
///
/// A source which reports that AI Studio is up to date ends the search as well: the order of the
/// sources decides, not the highest version. Every failure, whatever its kind, leads to the next
/// source.
pub async fn ask_in_order<S, T, E, F, Fut>(sources: &[S], mut check: F) -> SourcesAnswer<T>
where
    S: Clone + Display,
    E: Display,
    F: FnMut(S) -> Fut,
    Fut: Future<Output = Result<Option<T>, E>>,
{
    for source in sources {
        match check(source.clone()).await {
            Ok(Some(update)) => {
                info!(Source = "Updater"; "The update source {source} offers an update.");
                return SourcesAnswer::Found(update);
            },

            Ok(None) => {
                info!(Source = "Updater"; "The update source {source} reports that the app is up to date.");
                return SourcesAnswer::UpToDate;
            },

            Err(error) => warn!(Source = "Updater"; "The update source {source} failed: {error}"),
        }
    }

    SourcesAnswer::AllFailed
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
    ask_in_order(sources, |source| check_source(app_handle, source)).await
}

/// Asks a single update source whether a new version exists.
async fn check_source(app_handle: &AppHandle, source: UpdateSource) -> Result<Option<Update>, tauri_plugin_updater::Error> {
    app_handle
        .updater_builder()
        .endpoints(vec![source.0])?
        .configure_client(|client| client.connect_timeout(CONNECT_TIMEOUT).read_timeout(READ_TIMEOUT))
        .build()?
        .check()
        .await
}

#[cfg(test)]
mod tests {
    use super::*;
    use futures::future::{ready, Ready};

    /// Answers like the given sources would, and notes which sources were asked.
    fn fake_sources<'a>(
        answers: &'a [(&'static str, Result<Option<u32>, &'static str>)],
        asked: &'a mut Vec<&'static str>,
    ) -> impl FnMut(&'static str) -> Ready<Result<Option<u32>, &'static str>> + 'a {
        move |source| {
            asked.push(source);
            let answer = answers.iter().find(|(name, _)| *name == source).map(|(_, answer)| *answer);
            ready(answer.expect("every source of a test needs an answer"))
        }
    }

    #[tokio::test]
    async fn the_first_source_which_offers_an_update_wins() {
        let answers = [("github", Ok(Some(2))), ("own server", Ok(Some(3)))];
        let mut asked = Vec::new();

        let answer = ask_in_order(&["github", "own server"], fake_sources(&answers, &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::Found(2)));
        assert_eq!(asked, ["github"]);
    }

    #[tokio::test]
    async fn a_failed_source_leads_to_the_next_one() {
        let answers = [("github", Err("404")), ("own server", Err("timeout")), ("gitlab", Ok(Some(3)))];
        let mut asked = Vec::new();

        let answer = ask_in_order(&["github", "own server", "gitlab"], fake_sources(&answers, &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::Found(3)));
        assert_eq!(asked, ["github", "own server", "gitlab"]);
    }

    #[tokio::test]
    async fn a_source_without_an_update_ends_the_search() {
        let answers = [("github", Ok(None)), ("own server", Ok(Some(3)))];
        let mut asked = Vec::new();

        let answer = ask_in_order(&["github", "own server"], fake_sources(&answers, &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::UpToDate));
        assert_eq!(asked, ["github"]);
    }

    #[tokio::test]
    async fn the_search_fails_when_every_source_fails() {
        let answers = [("github", Err("404")), ("gitlab", Err("not JSON"))];
        let mut asked = Vec::new();

        let answer = ask_in_order(&["github", "gitlab"], fake_sources(&answers, &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::AllFailed));
        assert_eq!(asked, ["github", "gitlab"]);
    }

    #[tokio::test]
    async fn the_search_fails_without_sources() {
        let mut asked = Vec::new();

        let answer = ask_in_order(&[], fake_sources(&[], &mut asked)).await;

        assert!(matches!(answer, SourcesAnswer::AllFailed));
        assert!(asked.is_empty());
    }

    #[test]
    fn a_source_is_named_by_its_host() {
        let url = Url::parse("https://updates.example.org/api/v1/updates/stable/{{target}}/{{arch}}/{{current_version}}").unwrap();
        assert_eq!(UpdateSource(url).to_string(), "updates.example.org");
    }

    #[test]
    fn the_configuration_requires_signed_versions_and_starts_with_github() {
        let tauri_config: serde_json::Value = serde_json::from_str(include_str!("../tauri.conf.json")).unwrap();
        let updater_config: tauri_plugin_updater::Config = serde_json::from_value(tauri_config["plugins"]["updater"].clone()).unwrap();

        assert!(updater_config.require_signed_version);
        assert_eq!(updater_config.endpoints[0].as_str(), "https://github.com/MindWorkAI/AI-Studio/releases/latest/download/latest.json");
    }
}