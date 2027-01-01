# AGENTS.md

These instructions cover the indexing pipeline in `app/MindWork AI Studio/Tools/Services/Indexing/` and
`DataSourceEmbeddingService`. They add to the `AGENTS.md` in the repository root, which applies here as
well.

## Indexed data sources

The parts:
- **`IIndexedDataSource`** (`Settings/`) - what indexing needs to know about a data source: confidence level,
  embedding provider and chunk settings. `IDataSourceBase` is what every data source has. Implement
  `IDataSource` on top only when classic RAG, Semantic Search and the agents should see the data source. A data
  source kept in a list of its own implements `IIndexedDataSource` alone, and the compiler keeps it out of
  `DataSources`.
- **`IIndexedSourceIndexer`** - one per kind of data source. `Supports` claims the data sources, `ProcessAsync`
  finds and reads the documents of one run, and `TrackChanges` / `StopTracking` notice changes on their own.
  `FileSourceIndexer` is the reference: a file system watcher per data source, fingerprints over path, size and
  write time, and once a fingerprint changed, the hash of the content (`FileContentHash`), so a file saved again
  without edits keeps its chunks without being read.
- **`IndexedRunContext`** - one prepared run: both stores, the embedding provider, the manifest, the
  collection, and the scope for reporting prompt injections. `IndexDocumentAsync` embeds one document into a
  new generation, next to the version it had stored; `DocumentRunProgress.RecordDocumentIndexedAsync` completes
  it (`CompleteDocumentAsync`), and `CleanupFailedDocumentAsync` sorts out a failed attempt. A document indexed
  before keeps its stored version whatever the failure, so never remove its manifest entry on a failure. Once
  the embedding provider fails, the attempt asks it nothing more and reads the rest of the document for the
  chunks with a stored vector; a document with nothing stored stops at the failure, since none of its chunks
  could take over a vector. Either way, the attempt stays next to the stored version, so the next one reuses
  its vectors; one which stopped for any other reason goes. Between attempts, a document keeps two generations at
  most: the one its row names, and an attempt which stays for its vectors. A run of the file indexer removes the
  others of every file which did not change since (`IndexedRunContext.RemoveLeftoverGenerationsAsync`), since no
  attempt would ever come for it. A chunk whose text the document had stored before keeps its vector (`ReusableVectors`),
  found by the hash of exactly the text that goes to the embedding provider (`ChunkTextHash`), so hash whatever
  is sent, and send whatever is stored. The new chunks belong to the next generation, which is part of their
  ids (`IndexedDocumentIds.CreateChunkIdSource`), so they never overwrite an old chunk, not even for a mail,
  whose fingerprint never changes.
- **`EmbeddingDocument`** - one document: its key, its index row, its display name, and how to read its chunks.
- **`DocumentRunProgress`** - counts the documents, records indexed and failed ones in the stores, publishes the
  status, and completes or pauses the run.
- **`RunShare`** - how much one run may do before the other data sources get their turn: five minutes, and for
  a mailbox at most 500 mails. A large data source is indexed in steps, one run each. A run which returns
  `MORE_TO_DO` gets its next step in the back lane of `DataSourceRunQueue`, behind every data source which begins
  a pass, so a mailbox waits for one step at most.
- **`PauseBetweenSteps`** - a gap after every step which worked on documents, so that many people can share one
  embedding server. The next run, of whichever data source, waits for a random pause between the bounds which
  apply (`DataDataSourceIndexing.EffectivePauseRange` within `PAUSE_LIMITS`: 0 to 300 seconds, none by default),
  less the time which passed since the step ended. The pause lives in `Tools/Pauses/` and is shared with other
  features, so keep everything about the indexing out of it. Not to be confused with the pause of the indexing
  as a whole (`IndexingPauses`), which a backup takes.
- **Updates paused** - the user stops the updates of one data source (`IIndexedDataSource.UpdatesPausedSinceUtc`,
  `AreUpdatesPaused`), e.g., before checking out an old branch of a Git repository: no watcher, no sync interval
  of a mailbox, and no run, while the index stays searchable. Its status is `PAUSED` with the `PauseReason`
  `BY_USER`; a Git repository which holds a whole folder data source shows as `PAUSED` as well, with
  `OTHER_GIT_BRANCH` or `GIT_AT_WORK`. The code says "updates paused" throughout, since the indexing knows three
  other pauses: `IndexingPauses`, `PauseBetweenSteps`, and `PauseRunAsync`, which ends a step.
- **`IndexingPass`** - the steps of one data source, from its first step until one of them is done. It remembers
  which documents failed during an earlier step, so the next steps do not read them again, and which failures
  were reported to the user already.
- **`TextChunker`** - cuts text into chunks the embedding provider accepts. Pick one of its strategies; do not
  write a chunker of your own. It also says where each chunk starts and ends (`SourceLocation`: page, sheet and
  row, or line), from the segments the runtime delivered; never read a location back out of the chunk text.
  Only the pages go into the vector store, everything else about a location into the index store alone.

To add a kind of data source:
1. Write its indexer in `Tools/Services/Indexing/` and create it in `DataSourceEmbeddingService.CreateIndexers`,
   which hands every indexer the same `TextChunker`.
2. Gate it in `IsSupportedIndexedSource`, behind a preview feature of its own while it is new.
3. When the data source is not kept in `DataSources`, add its list to `GetConfiguredIndexedSources`. Every lookup
   by id and every pass over all data sources goes through it: the startup hash check,
   `QueueAllInternalDataSourcesAsync` and `RefreshWatchers`.
4. Keep whatever the kind has to remember beyond its documents in tables of its own in the index store, added
   by an EF Core migration (see `app/MindWork AI Studio/Tools/Databases/AGENTS.md`).
5. Report every status through `DocumentRunProgress`, so all rows of the embedding page behave alike.
6. Work in steps. Give the indexer its `Share`, and ask `DocumentRunProgress.HasDoneItsShare` before every
   document. Leave out the documents which failed during an earlier step of the pass: either ask
   `SkipIfFailedEarlierInPass` per document, or sort them out up front like `FileSourceIndexer.PartitionFiles`
   and count them with `RecordFailedEarlierInPass`. Once the share is done, return what `PauseRunAsync`
   returns: it decides whether the data source carries on in another run, or stops because its embedding
   provider failed for everything. A run which takes more than twice its share without asking once ends up as
   a warning in the log, while every other data source waits.
7. Filter everything the indexer reads: files through `ExtractedFileText.ReadAsync`, any other content through
   `PromptInjectionGuardService.SanitizeAsync`, both with `IndexedRunContext.PromptInjectionScope`. The service
   opens that scope per run, so the user hears about a run once, when it is over. Begin no action of your own
   in the indexer, or the user hears about one run several times.
8. Count what the index holds without a run in `CountStoredDocumentsAsync`, for the row of a paused data source,
   and ask `IndexRemovalGuard` before removing documents in bulk; `ApprovePendingRemovalAsync` records the
   agreement of the user, see "A mass removal waits for the user" below. `DescribeStoredGitRepositoriesAsync`
   returns none for a kind without Git repositories.

Rules which are easy to break:
- **A document key is not a path.** Only files use their full path as the key. Never pass a key through the
  `Path` APIs: on Windows, `Path.GetFullPath` reads a key like `mail:…` as a file with an alternate data stream.
- **Ids and signature are pinned.** The formats in `IndexedDocumentIds` and the embedding signature
  (`DataSourceEmbeddingService.BuildEmbeddingSignature`) are fixed by tests, because every stored chunk and every
  index depends on them. `CHUNK_METADATA_VERSION` and `MAIL_TEXT_VERSION` are frozen: raising one rebuilds every
  index it is part of, so raise it only when every stored vector is wrong. A change to how documents are read, or
  to what is stored next to a chunk, raises neither. A new value which old chunks may lack without being wrong,
  such as the end page of a chunk, reads as unknown, and a chunk gains it once its document is indexed again.
- **A new embedding signature drops the index only after the check.** The index store keeps the chunking
  signature (`BuildChunkingSignature`) next to the embedding signature. When only that one stayed, only where
  the model runs changed, and `EnsureCompatibleManifestAsync` first asks the new embedding provider for the
  vectors of some stored chunks (`EmbeddingEquivalenceCheck`, each at a cosine similarity of at least
  `EmbeddingEquivalence.MIN_COSINE_SIMILARITY`). The same vectors keep the index and store the new signature with
  it, other ones reset it, and a provider which cannot be asked keeps the index and ends the run
  (`StoredIndexDecision.HOLD`), so a server which is down for a moment never costs a whole index. A new setting
  which changes how a text is cut goes into both signatures, one which only names where the model runs into the
  embedding signature alone. Decide about a stored index nowhere else, and send the probes only to a provider
  which passed `AllowsEmbedding`. The dialogs compare as well before they ask
  (`DataSourceEmbeddingService.CompareWithStoredIndexAsync`), but only to leave out of the question what the new
  embedding provider keeps: the run checks again and decides.
- **A search finds the generation the row of a document names, and nothing else.** A row whose chunk count is
  zero names none yet. The keyword search joins on it (`SqliteIndexStoreClientImplementation.MatchChunks`), and
  the vector search leaves out `IndexStoreClient.GetHiddenChunksAsync`, which the runtime matches against the
  `generation` of every point. A new way to search the index, or to list chunks for a search, follows the same
  rule, or it finds failed attempts and documents which are not complete. Write a chunk into the index store
  before its point into the vector store, and remove the point before the chunk: a point the index store does
  not know cannot be hidden.
- **The service decides when, the indexer decides how.** Whether changes are tracked at all depends on the
  automatic refresh setting and the startup hash check, and only the embedding service decides that.
- **Paused updates live in the service alone.** `QueueDataSourceAsync` holds a paused data source
  (`HoldPausedDataSourceAsync`), whoever asks for a run, and reads the pause from the settings, never from the
  data source passed along, which may be a copy from before. `RefreshWatchers` tracks no paused data source, and
  `ProcessDataSourceRunAsync` looks the data source up again after the run gate. Never filter paused data sources
  out of `GetConfiguredIndexedSources` or `IsSupportedIndexedSource`, or they vanish from the search. Never prepare
  a run only to count, either: `PrepareIndexedRunAsync` throws away an index whose embedding settings changed,
  which a paused data source has to keep until the user resumes it.
- **A mass removal waits for the user.** Before a run removes documents which are gone, it asks
  `IndexRemovalGuard.Decide`: at least 100 documents and at least a fifth of the index are held back, and for a
  folder also at least 500 chunks and at least a fifth of all chunks (`IndexRemovalChunks`), since a few large
  files cost as much to embed again as many small ones. They wait until the user agrees to exactly that number of
  documents or pauses the updates instead (`MASS_REMOVAL_PENDING`). A run which holds
  back removes nothing; the file indexer changes nothing at all then and stores no source hash, so the next run
  finds the same files gone and asks again. For files, only what vanished from the disk counts
  (`GetVanishedFiles`), never what the user left out by patterns, exclusions or the size limit. The agreement for
  a folder lives in memory (`HeldBackRemovals`), that for a mailbox in the index store.
- **A renamed file keeps its embeddings.** Before the guard, a run of the file indexer pairs the stored files
  which vanished with the new files of the same size, write time, and extension (`RenamedFiles`), and moves each
  pair: first the vectors, then the index store, then the manifest (`MoveStoredFileAsync`). When every stored
  file of such a group knows the hash of its content, the new files are hashed and paired by it; otherwise only a
  group of one old and one new file is paired. A file renamed and changed is read anew; neither an attempt which
  broke off nor audio or video left out for want of a transcription provider is paired. A file which vanishes
  while it is read ends the step without a failure (`VanishedFileCheck`, `FileVanishedException`): the attempt
  goes, and the next step lists the files anew, so a renamed file is read under its new name instead of being
  embedded to its end under the old one.
- **A file which changed since it was listed is not read.** A run lists all files with their fingerprints first
  and may come to the last of them minutes later. Right before it reads a file, it compares the fingerprint
  again, and leaves a file with other content to the next run (`DocumentRunProgress.RecordChangedSinceListing`).
  Never take over the new fingerprint and read on: when the user checked out another branch of a Git repository
  meanwhile, only a new listing holds that repository, so the files of the other branch would end up in the index
  despite `PinGitBranches`. A file which changes while it is read fails after embedding (`FileChangedException`).
  Both are common, so the log says so without a stack trace, and in one line per run for all files not read.
- **A Git repository on another branch is out of reach, not gone.** With `DataSourceLocalDirectory.PinGitBranches`,
  `GitBranchBinding` keeps every Git repository of a folder data source on the branch the index holds, stored in
  the table `git_repositories`. A repository with another branch, a detached HEAD, or Git at work (`index.lock`)
  is held like a folder which cannot be read: the traversal skips it (`FileEnumerationResult.OutOfReachDirectories`),
  its stored files count as kept, and none of them counts for a mass removal. A run stores the bindings only once
  it got past `IndexRemovalGuard`. Read Git from its files (`Tools/Git/GitWorkTree`), never by running git. When the
  user chooses the branch checked out instead, only `switch_approved_utc` is set: the next run binds whichever
  branch is checked out by then, and removes the files gone with the switch without asking. Every run records
  every repository with its `DataSourceGitRepositoryState` in the status (`GitRepositories`), so the page lists
  them all. Without `PinGitBranches`, the binding only looks: it records each repository as `FOLLOWS_CHECKOUT`,
  keeps none, stores nothing, and the watcher listens for no `HEAD`.
- **Only `HEAD` and `index.lock` of a repository start a run.** Git writes `index.lock` with nearly every command,
  and an IDE asks for the status every few seconds. So `GitBranchWatch` counts `HEAD` only directly in the Git
  folder of a repository which the last run saw, never `logs/HEAD`, and `index.lock` only for a repository which
  the last run held because Git was at work. Every run reports the Git folders it saw (`WatchGitBranches`), and
  those outside the watched folder get a flat watcher of their own.
- **Never create a watcher from within the failure of another one.** A folder which cannot be watched, such as a
  SharePoint site opened through WebDAV, raises `FileSystemWatcher.Error` while the watcher still starts, on the same
  stack. A handler which creates the next watcher right away nests one start into the other until the stack overflows,
  and that ends the process. Every watcher of `FileSourceIndexer`, that of the folder of a data source as well as that
  of a Git folder, is therefore a `GuardedWatcher`, which keeps such a failure until the start is over. The indexer asks
  such a folder no more until tracking starts anew, its configuration changes, or the user refreshes the data source
  (`IIndexedSourceIndexer.CannotWatch`, `DataSourceEmbeddingService.RetryRefusedWatcher`), and such a Git folder no
  more until the Git folders a run reports change. A watcher of a data source which failed later is created anew after a growing
  delay, whether its retry or a queued data source starts it; one of a Git folder by the next run. An
  `InternalBufferOverflowException` is no failure: the watcher lost some changes but goes on working, so it stays, and
  a run finds what it lost.
- **A pause stores the source hash only when a partial index may be searched.** A stored source hash tells the
  data source selection that a run got through the whole data source (`IsIndexAwaitingRebuild`). Files pass
  `null` to `PauseRunAsync`, so a folder stays out of the selection until its first indexing or its rebuild is
  complete. The mailbox passes its hash, since every mail it indexed can be searched right away.
- **A mailbox sync opens only the folders which changed.** Before it opens anything, a run asks how each folder
  stands and compares that with `MailboxBaseline`, what the last run was told. A folder which stands the same stays
  closed, unless the run is a full pass: the first one after a start, one about every hour
  (`MailboxBaseline.FULL_PASS_INTERVAL`), and every one the user asks for. A partial pass comes across only the
  mails of the folders it opened, so never conclude there that a mail is gone because it did not turn up; only the
  list of the folders is complete in every run. Keep in the baseline what the server told before the folder was
  opened, never what it told while opening it: a mail which arrives in between would stay unseen until the next
  full pass. Only a run which got through everything, without a failed mail, leaves a baseline. A setting which
  decides which mails belong into the index goes into `MailboxBaselineScope`, so that changing it brings a full pass.
- **Several mailboxes may share one account.** Each has an index and a root folder of its own, but the folders on the
  server are the same. Ask `SettingsManager.GetMailAccount` what the other ones need. No index holds the mails of a
  folder for deleted mails, whichever mailbox of the account it belongs to (`MailFolderSelection`): the AI would still
  find what it deleted for another one.
- **Only a run and a lease sign in to a mail server.** Every refused attempt brings an account closer to being locked,
  so besides the connection test of the dialog, one place alone signs in, `MailboxSignIn`, with a single attempt, and
  never after a refused one. Only `MailboxIndexer` uses it, for a run and for a lease, both behind the gate of the
  mailbox (`MailboxConnectionGates`): whoever comes later waits, even to sign in anew. A run does not close its
  connection but hands it to the `MailboxWatch` of the mailbox, which waits with it for changes (`IDLE`, or asking
  every minute) and asks for the next run; that run takes the connection over. So a mailbox has one connection, and
  whoever took it out of the watch owns it and closes it. A run which the user asks for signs in anew all the same, so
  that it really checks a changed password, and so does a run whose connection does not answer; a run which failed
  hands none back. A connection which breaks ends the watch, and a run follows after a growing delay. After three
  connections in a row which lasted less than one interval, the watch gives up until a restart, a refresh by the user,
  or saved settings, so no network can make AI Studio sign in more often than without a watch.
- **Whoever needs a mail server outside a run borrows the connection.** Showing a mail goes through
  `DataSourceEmbeddingService.UseMailboxConnectionAsync`, changing mails through `ChangeMailboxAsync`, and what several
  mailboxes of an account have in common, such as the name of a folder, through `ChangeAccountAsync`. All of them know
  the password, the refused sign-ins, the allowed servers, and the pause of a backup, so nobody else has to. A lease
  holds the gate for at most a minute from the ready connection (`MailboxIndexer.LeaseLimit`), since a run which
  waits for it keeps every other data source waiting. Hand `MailboxLease.CommandToken` to every command and nothing
  else: a command which is cut off costs the connection, and the next one needs a sign-in. Whoever loses interest
  ends the work between two commands, with `ThrowIfStopped`. The watch gets the connection back with everything it
  knew (`TakenMailboxConnection`), so that no sync follows; a connection a lease signed in with is closed, since only
  a run knows how the folders stand. A lease which reads writes nothing to the index: what it found out, e.g., that a
  mail is gone, reaches the index with the next run.
- **Whoever changes mails lets the index follow within the same lease.** A run which waits for the connection begins
  right afterward and reads the index only then. Were the index behind, the run would take every moved mail for a
  deleted one and hold a large move back as a mass removal (`IndexRemovalGuard`); a mailbox whose updates are paused
  gets no run at all. So after each step, change the index through `MailboxChangeLease.IndexStore`, without any
  token, before the next step. Such a lease counts as somebody who writes to the stores, so a backup waits for it,
  and it waits for a backup (`IndexingPauses.TryBeginWriting`). Ask `MailboxChangeLease.ShouldEnd` before each step,
  and carry on with another lease when it says so. A command which fails or takes too long leaves open whether the
  server carried it out: never repeat it, but look how the folders stand. The same holds for a folder which gets
  another name: a run would take it for a new one, and its old name for a removed folder. `ChangeAccountAsync`
  therefore keeps the runs of the other mailboxes of the account waiting too, so let their indexes follow as well
  (`MailAccount.OtherMailboxIds`). It works for one account at a time, so that two of them never wait for each other;
  never begin another lease inside one.
- **The comparison decides whether a mailbox changed, never the announcement.** Servers announce late, forget to, or
  announce what is none, and they announce only the changes of the one open folder. So the watch closes the folder
  after every wait and compares how the folders stand with `MailboxBaseline`: all of them when the server tells
  about them in one answer, otherwise the watched one each time and all of them at least once per interval. A run at
  the interval is left out only when that comparison is recent and no full pass is due (`MailboxWatch.IsUpToDate`),
  by the clock of the system, so that a computer which slept syncs again. A comparison which found nothing new moves
  `LastSyncUtc` of the status forward, but stores nothing.
- **Never wait for an answer of a mail server without a limit.** Gmail ignores the end of a wait which took five
  minutes, and `ImapIdleSession` of MailKit then waits forever, whatever token it got. A wait therefore ends after
  four minutes (`ImapMailboxConnector.LONGEST_WAIT`), and a server which does not answer within seconds loses the
  connection. Never wait for the watch while tracking starts or stops either: it calls back into the service, which
  refreshes the tracking.
- **A mail server is asked what it can do, never who runs it.** Whatever depends on the server follows from the
  capabilities it names after the sign-in, not from its provider, and works without each of them.
  `MailServerCapabilitiesLog` writes them on the level Info, so that users can send the line to the support: first
  what matters for a mailbox, in words for somebody who does not know IMAP (`MailServerCapabilities.Explanation`),
  then all names. The line comes with the first connection after a start, with every sync and connection test the
  user asks for (`Repeat`), and when the server says something else than before, but never with every connection.
  Keep its words true when AI Studio starts to use a capability. The names are the only text of a server which goes
  into the log; otherwise, a line names the mailbox by its id, and a folder by its number in the run.
- **Test a sync with `ScriptedMailbox`, never with an account.** It is a mailbox with folders and mails on a
  `ScriptedImapServer`, which speaks IMAP with the real client in memory. `MailboxSyncTests` syncs one several times,
  changes it in between, and checks what each run asked the server; `MailboxWatchTests` lets the server announce
  changes, `MailboxLeaseTests` and `MailboxChangeLeaseTests` borrow the connection, and `MailFolderWaitTests` lets it
  misbehave while the client waits. The watch works in the background in the tests as well: wait for what it does
  with `ScriptedImapServer.WaitUntilAsync`, never for a fixed time.
- **Every run and every change passes the pause.** A backup pauses the indexing with `PauseIndexingAsync` while it
  copies the stores. Runs wait for the end of a pause in `ProcessDataSourceRunAsync`, in front of the run gate, so
  start every run there. A run which starts any other way writes to the stores while they are copied, and the backup
  holds two stores which do not fit together. A lease which changes mails asks the pause behind the gate of its
  mailbox. Discarding the stored index of a data source, when it is deleted or repaired, waits for the end of a pause
  as well (`WaitWhilePausedAsync`); the user interface asks `IsIndexingPaused` first and tells the user instead of
  waiting.
- **The pause between steps lies behind the run gate.** `ProcessDataSourceRunAsync` waits for it right after
  `runGate.WaitAsync`, before the run resolves anything: only one run waits, its token ends the wait, and its
  data source still shows as queued. Never wait for it in an indexer, where the run would hold its signature and
  its stores, and show as running. Afterward, the run looks up its data source anew, since the user may have
  changed it meanwhile. A step opens a gap only once it asked `HasDoneItsShare` (`IndexedRunContext.ShareStartedUtc`),
  so a run which found nothing to read leaves none, and a startup check over unchanged data sources does not
  slow down.
- **A pass lives only while the last step left more to do.** The service drops the pass of a data source after
  every other outcome and every exception, and when the stored index is reset. A retry the user asks for, and a
  step with other embedding settings or another selection of documents, begin a new pass
  (`IndexingPass.ContinueOrBegin`). A pass kept beyond that
  leaves out documents which would work by now, for example once the embedding provider is reachable again.
