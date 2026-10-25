# Quiz answers and online lookup

Version **1.0.280** adds **Database + random (no API)** in **QUIZ & RAFFLE**.
The new option is OFF by default. Turn it ON, calibrate the quiz/answer areas,
then enable **Quiz Solver** (or click **Solve Now**) to answer without an API key.
The bundled database is always checked first. If it cannot establish an answer,
one of the 2–12 detected answer buttons is chosen randomly and may be wrong.
This also applies when local OCR/database reading fails. Random choices are
labeled **Random (no API)**, **Guess=true**, with **0%** confidence and no source;
answer history never turns them into verified database facts.

In this mode no ChatGPT/API request or key prompt occurs, even with a saved key;
the model selector is disabled. To use ChatGPT instead, turn the option OFF and
explicitly save **your own OpenAI API key** with **Set API Key**. The mode choice
is saved with settings/profiles, but loading it keeps Quiz Solver OFF. Changing
the mode cancels an in-flight lookup. Both modes retain calibration, complete
layout detection, changed-window checks and click revalidation. Neither mode
clicks an incomplete/changed layout. Random mode does not enable raffle entries,
change raffle notifications, or authorize input just by opening the tab.

With the new option **OFF**, the Quiz tab distinguishes three kinds of question:

| Question | Behavior |
| --- | --- |
| Kathana / Tantra Online game facts | Read the question and choices with local Windows OCR, then search the bundled Kathana index first. A confident local match avoids the API entirely. Unresolved questions use the existing OpenAI/web lookup. |
| General knowledge | Answer directly at 85% confidence or higher; use search for uncertain, obscure, or time-sensitive facts. Sourced answers require at least 75% confidence. |
| Personal trivia about GMs/admins | Require a real web source and at least 85% confidence. Unknown preferences or biographies are skipped. Game mechanics or event rules mentioning a GM still require a game-fact lookup. |

The embedded `QuizKnowledge.dat` includes the full text published by the [Kathana wiki](https://kathana.gitbook.io/wiki), 124 joined wiki quest records, NPC coordinates and portals, and the server parameter export: 813 monster/boss records, 3,042 item records, and 591 quest definitions. It covers maps, jobs, skills, item descriptions and equip requirements, quest objectives and rewards, refining, Chaturanga, Kruma/caste Master Points, Biryu siege, gods, and a curated Tantra mythology reference. Server records come from the [Kathana data repository](https://github.com/dBuena/Kathana) linked by the wiki. Shared Tantra and mythology material is labeled by source and does not claim to be a Kathana-specific rate or mechanic.

The knowledge payload is GZip-compressed, AES-encrypted, and included as a managed assembly resource. The published single-file application contains it inside the EXE and decrypts it only in memory. It is obfuscation against casual extraction rather than protection against a determined reverse engineer, because an offline application must also contain the decryption material. Runtime answer history must remain writable, so it is stored outside the immutable EXE as one Windows DPAPI-encrypted field; old plaintext history is migrated to that field during the next save.

The local matcher requires a complete answer choice and every distinctive question term to be supported by a specific fact, with exactly one supported choice. Structured records preserve relationships: a monster's attack value or drop rate cannot answer a question about its level. Partial names, ambiguous options, negation and comparative questions fall through to AI instead of causing a speculative click. Local results appear as **Local Kathana index** in the current answer and history.

Version 1.0.267 removes the first-button fallback formerly used when an API key
was missing or an answer failed validation. Local OCR/index errors also reach AI
when configured. Unknown personal GM trivia is no longer guessed. The status/log
shows the selected model when AI lookup is sent and when its answer is clicked.
If the key cannot be decrypted on a different Windows account, use **Set API
Key** in Quiz; no answer is clicked without a supported result in AI mode.
Version 1.0.280's explicit offline option permits a labeled random selection,
without changing this evidence policy for AI results.

When Quiz Solver is enabled, it decrypts and indexes the bundled data in the background and prewarms Windows OCR before scanning. Each quiz normally uses one OCR pass for the question and every choice; an unreadable region alone receives a separate retry. An inverted token index, wording aliases, and unique one-character OCR corrections make local matching fast while retaining the confidence-margin safety check. After a click, the status and log show detection, OCR, database search, verification, click, and total timings.

## Speed and request limits

Quiz offers **GPT-6 Luna — Fast / Cheap** (default) and **GPT-6 Astra — Ultrafast / Expensive**. The user chooses the model in Quiz; the profile stores its API ID, independently of Trade's GPT-5 nano model. Older `gpt-5.4-mini` and `gpt-5-mini` settings migrate to Luna. Luna uses `service_tier: fast` and `reasoning.effort: none`; Astra uses `service_tier: ultrafast` and `reasoning.effort: low`. These are speed/cost labels, not measured Kathana quiz latency or accuracy. The response budget remains 1,600 tokens, including reasoning and structured answer output. See the [Fast](https://developers.openai.com/api/docs/guides/fast-mode) and [Ultrafast](https://developers.openai.com/api/docs/guides/ultrafast-mode) API guides.

When local lookup is inconclusive, the fallback uses a single Responses API request with both existing images and the hosted `web_search` tool. It also receives the OCR question, numbered choices and up to six relevant bundled facts (at most 6,000 characters), each with its source. These candidates are advisory; AI must verify the visible answer and use web evidence for game questions. Search context is `low`, with at most two tool actions. If it returns a game answer without executing search, one additional request makes search mandatory. There is no silent fallback to an unsourced guess.

All requests in one solve share a 30-second client deadline. The selected model and tier remain fixed during mandatory-search retry. An unavailable tier or a response explicitly reporting a lower tier produces an error instead of silently switching processing. A timeout, unsupported search, rate limit, incomplete response, or unresolved answer causes no click. Automatic retries wait 15 seconds; **Solve Now** can explicitly retry sooner. The local preview continues refreshing during requests and retry delays.

Screen-refresh ticks do not themselves call OpenAI. Actual web searches have additional tool charges plus model token usage; see [OpenAI web search documentation](https://developers.openai.com/api/docs/guides/tools-web-search) and [API pricing](https://developers.openai.com/api/docs/pricing).

## Evidence and clicking

- The parser checks completed API output and matches the selected source URL against actual search-source metadata or URL citations. Merely putting a URL in model-generated JSON is insufficient.
- The current answer and saved history show the answer method and a clickable source. The answer cell's tooltip includes the short supporting explanation. A matched source URL establishes provenance, not a guarantee that the model interpreted the page correctly.
- Historical records retain their previous guess flag and are labeled **Legacy** when no method was saved. They are not reused as verified answers.
- First-button and approximate grid fallbacks remain removed. AI answers must pass the evidence policy. The explicit **Database + random (no API)** option separately permits an unverified random choice among actual detected buttons.
- Before clicking, the solver checks the selected process and client size and compares the current quiz and answer images against the original. The existing foreground 10-click burst remains. Image hashes are approximate change detection, not proof of identical text.
- Quiz may remain enabled while RESU is running. Both input paths run through the WinForms UI thread, so each synchronous click/key operation completes before another UI input operation begins.
- The API-key dialog explains that calibrated quiz images go to OpenAI and question text can be used for web searches. Keys remain encrypted using the existing Windows-account storage.

## Offline verification

Run:

```powershell
dotnet run --project tests/QuizSolver.Tests/QuizSolver.Tests.vbproj
```

The test transport never reaches the network. Tests cover model/tier/effort selection, saved model IDs, grounded corpus matches, false numeric/partial-name matches, ambiguity, local-failure-to-AI routing, missing keys, rejected guesses, invalid mappings, unsafe/invented URLs, split response text, bounded database context, mandatory-search retry, tier rejection, rate limits, unsupported tools, and cancellation. Live API behavior, actual quiz accuracy, and in-game timing remain unverified.
