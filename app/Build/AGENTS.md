# AGENTS.md

These instructions cover preparing a release and crediting contributors. They add to the `AGENTS.md` in
the repository root, which applies here as well; its "Changelogs" section explains how to write the
changelog entries.

## Release Process

1. Create changelog file: `app/MindWork AI Studio/wwwroot/changelog/vX.Y.Z.md`
2. Check that every contribution in the release is credited, see "Crediting contributors" below. The
   authors of all pull requests merged since the last release are listed by
   `gh pr list -R MindWorkAI/AI-Studio --state merged --limit 1000 --search "merged:>=<YYYY-MM-DD>" --json author --jq '[.[].author.login] | unique | .[]'`,
   with the date of the last release tag from `git log -1 --format=%cs <last release tag>`; skip bots
3. Commit changelog
4. Run from `app/Build`: `dotnet run -- release --action <build|month|year>`
5. Create PR with version bump and changes
6. After PR merge, maintainer creates git tag: `vX.Y.Z`
7. GitHub Actions builds release binaries for all platforms
8. Binaries uploaded to GitHub Releases
9. Once the release is published, update the wiki (`MindWorkAI/AI-Studio.wiki`): carry the "Wiki" sections
   of the pull requests merged since the last release into it, mark what needs the new version with
   "Requires AI Studio vX.Y.Z or newer", and raise the version in `_Footer.md` and `de/_Footer.md`. The
   pull requests are listed by the command of step 2 with `--json number,title,body` and without `--jq`.
   The release command reminds you of this step when it is done.
10. Once the release is promoted on GitHub, run from `app/Build`: `dotnet run -- mirror-release`. It brings
    the release to the update mirrors, see "Mirroring a release" below. The release command reminds you of
    this step as well.

## Mirroring a release

AI Studio asks GitHub, `updates.mindworkai.org`, and GitLab for updates, in this order, see "Updates come
from several sources" in `runtime/AGENTS.md`. The pipeline publishes a release on GitHub only. The command
`mirror-release` brings the promoted release to both mirrors, from the computer of the maintainer, so that no
token and no key of the mirrors lies in the pipeline. With `--dry-run`, it checks the release and the access
to both mirrors and names what it would upload and remove, without changing anything.

What the command needs on that computer:

- rsync 3, first on the PATH, e.g., through `brew install rsync`. macOS brings openrsync, which the server
  refuses.
- The SSH alias `mindwork-updates` for the user `updates-upload` on `updates.mindworkai.org`, with a key of
  its own. On the server, `authorized_keys` confines the key to
  `restrict,command="umask 022; exec /usr/bin/rrsync /srv/updates"`. Keep the `umask`: the server sets 077
  for every login, and Caddy could not read the files otherwise.
- A token of the GitLab service account which is maintainer of `mindworkai/ai-studio` and of no other
  project, with the scope `api`. The command asks for it without showing it, unless `AI_STUDIO_GITLAB_TOKEN`
  holds it. A token runs out after a year at the latest, and the command warns 30 days before.

What the command does, and what a change to it has to keep:

- **Files first, the manifest last.** The server gets its `latest.json` after all files of the release, from
  rsync, which renames a complete temporary file into place; never add `--inplace`. GitLab announces the
  version once the command creates the release, after all files of the package.
- **The signatures stay as they are.** The `latest.json` of each mirror differs from the one on GitHub only
  in `platforms.*.url`, which points to the downloads of that mirror.
- **A mirror never goes back.** One which already announces a newer version is skipped. The same version
  runs through again, which completes a run which ended halfway; files which are already there are skipped.
- **Old releases go.** The server keeps the newest 10 releases, GitLab the newest 3, and both always keep
  the one just mirrored. Folders below `releases/` on the server whose names are no versions stay untouched.
- **Files from a folder carry the names of the release page.** `--from <folder>` is the way when GitHub
  fails. The folder holds the files with the names which the release page on GitHub shows, dots instead of
  spaces, `latest.json` included.
- **The tag reaches GitLab through Gitea.** A release on GitLab needs its tag. When it is missing, sync the
  pull mirror of AI-Studio in Gitea, then its push mirror to GitLab. A tag pushed to GitLab directly vanishes
  with the next push of Gitea, and the release on GitLab with it.
- **A failing mirror does not stop the other one.** The command ends with 0 only when both mirrors serve the
  release and the final check passes, which asks every address of `tauri.conf.json` the way AI Studio does.
  Until then, the downloads stay in the temporary folder, so a second run starts at once.

## Crediting contributors

When a pull request is merged, or a release is prepared, check both places where we thank contributors.
This holds for everybody except the maintainer, members of the core team included, not only for external
contributors:

- **The changelog entry of the change.** Thank the contributor at the end of the entry, in the form
  ``<first name> <last name> (`<GitHub username>`)``, and call a first contribution out as such.
- **The "Code Contributions" list on the supporters page** in `app/MindWork AI Studio/Pages/Supporters.razor`.
  Add contributors who are not listed yet, one
  `<Supporter Name="<GitHub username>" Type="SupporterType.INDIVIDUAL" URL="https://github.com/<GitHub username>" Acknowledgment="@T("…")"/>`
  each, at the end of the list. The list is sorted by the first merged contribution of each person; someone
  whom the changelog thanks for work inside another person's pull request counts from that pull request on.

The acknowledgment calls the person by their first name, unless the credit choice below rules out their
name, and says what they built. It never compares contributors or counts their contributions, and the
order of the list is chronological only. Bug reports
alone and commissioned work outside this repository get no entry on the supporters page; the changelog may
still thank them.

**Ideas, expertise, and concepts.** A person whose idea, expertise, or concept shapes a part of AI Studio,
such as the researcher who designed an assistant and wrote its content, gets an entry in the list "Ideas,
Expertise, and Concepts" on the supporters page, also without any contribution to this repository. The maintainer decides who counts, and the person agrees
to be named. Their entry gives their full name, since they may have no GitHub account, and links to a page
of their own if they have one:
`<Supporter Name="<first name> <last name>" Type="SupporterType.INDIVIDUAL" URL="<their page>" Acknowledgment="@T("…")"/>`,
or without `URL`. The list is sorted by when the idea, expertise, or concept came to AI Studio.

The credit choice in the pull request template is binding:

- **"Credit me with my GitHub username only":** use the GitHub username alone. No real name, neither in
  the changelog nor in the acknowledgment text.
- **"Do not credit me":** neither a changelog mention nor an entry on the supporters page.
- **No choice ticked, or a pull request from before the template:** the GitHub username plus the name, when
  the contributor shows it publicly on their GitHub profile (`gh api users/<GitHub username> --jq .name`)
  or an earlier changelog already thanked them by that name.

Acknowledgments on the supporters page are `T()` texts, so the two steps of "Localization" in the root
`AGENTS.md` apply: remind the developer to run the localization, then review the German value.
