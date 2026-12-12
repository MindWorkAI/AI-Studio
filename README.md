# MindWork AI Studio
<img src="app/MindWork%20AI%20Studio/wwwroot/svg/banner.svg" alt="MindWork AI Studio Banner"/>

Are you new here? [Read here](#what-is-ai-studio) what AI Studio is.

## News
<details open>
    <summary>
    <h3 style="display:inline-block">
        Features we have recently released
    </h3>
    </summary>

- v26.12.1: Added the BeyondFacts Lab as a prototype, which helps researchers prepare for a challenging appearance in public; added the Model Comparison assistant, which lets you compare two models blindly; the Translation assistant, the Grammar & Spelling Checker, and the Rewrite & Improve Text assistant now work on whole Word, PowerPoint, LaTeX, Markdown, and HTML documents and keep their formatting; added document templates, so you can export answers into the Word templates of your organization while the AI fills in their fields; added the confirmation of tool calls, and the Read Web Page tool now reads PDF and Office documents; added a way to compress a long chat and the choice between a formal and an informal form of address; switched the Hetzner provider to Hetzner's new Inference API, now with embeddings, and added support for Qwen 4; expanded enterprise IT support with document templates, tool confirmations, and disabled assistant categories; upgraded to .NET 10.0.16 with Microsoft's latest security fixes; and many, many more features, changes, and fixes.
- v26.11.1: Added the Mathematics tools as a prototype, so the AI calculates exactly and works with formulas right on your computer; added OneNote sections as a document type for chats, assistants, and local data sources; the chat now shows formulas from LaTeX code blocks, lets you copy and save them, and highlights code blocks itself; added a way to see the complete system prompt of a chat and an overview of all files you sent in it; added a setting for the size of the interface on each of your screens; you can now keep your own prompt guide in the Prompt Optimizer, and IT departments can roll out theirs; Semantic Search and the mail search no longer leave out matches; our installation and enterprise IT guides now live in the wiki; upgraded to .NET 10; and many, many more features, changes, and fixes.
- v26.10.1: Added your mailboxes as a data source in the prototype preview, so the AI can search and read your e-mails from any IMAP provider; added backups of all your data in a single file, for example, to move to a new computer; added the SWOT Analysis Assistant, and the Slide Assistant now creates PowerPoint files in the design of your own template; added a "Send to" menu to every chat message, so you can continue with an assistant or in a new chat; you can now import providers, chat templates, and more that a colleague exported, and chat templates can bring their own provider, profile, and workspace; added support for Mistral Large 4; AI Studio is now signed for macOS and Windows, so macOS opens it like any other app and Windows shows who published it; expanded enterprise IT support with prohibited providers, a prompt for your personal API key on the start page, and organization-wide management of mailboxes, backups, and imports; and many, many more features, changes, and fixes.
- v26.9.1: Added local RAG as a beta feature, so the AI can answer from the documents in your own folders and files; added Semantic Search, so a model searches your data sources itself whenever a question calls for it; added tools that AI models can use on their own, starting with Web Search, Read Web Page, and Search Confluence, available in chats, assistants, batch runs, document analysis policies, chat templates, and assistant plugins; added a token count below the message field and knowledge about each model's context window; added support for OpenAI's GPT-6 Astra, Sol, and Luna, and model plugins for organizations that run their own models; you can now copy an entire chat or roll it back to an earlier answer; and expanded enterprise IT support with organization-wide management of tools and of how data sources are searched.
- v26.8.2: Added protection against prompt injection, so hidden instructions in documents, web pages, and retrieved content are removed before a model reads them; added IONOS' AI Model Hub and LiteLLM as providers, along with speech-to-text and embeddings for Hugging Face, Helmholtz Blablador, GroqCloud, and GWDG SAIA; added knowledge about the latest AI models like Claude Opus 5 & Sonnet 5, Gemini 3.6 & 3.7, and Grok 4, and corrected the abilities shown for many models across all providers; added provider logos throughout the app; AI answers can now be exported as Word, OpenDocument, LaTeX, Markdown, or a webpage, with tables saved separately as spreadsheets; greatly reduced memory usage when working with large documents; and expanded enterprise rollouts to cover every kind of plugin.
- v26.8.1: Added Hetzner's EU-hosted inference API as a provider, along with support for the latest open-source models like DeepSeek V4, GLM 5.2, Kimi K2.7 & K3, and Qwen 3.6 & 3.8; added the Visual Briefing Assistant as a preview feature and the Batch Processing Assistant to process entire folders of documents in one run; you can now share, import, and delete plugins; greatly improved working with files, including much better Word and OpenDocument support; expanded enterprise IT support with configuration priorities, test configurations before rollout, and policies for plugin sharing and imports.
- v26.7.3: Added support for the latest OpenAI, Anthropic, and Google models; introduced audio and video transcription, a log viewer assistant, and AI-assisted editing and code management in the Assistant Builder; expanded presentation support with OpenDocument files, speaker notes, comments, and metadata; and improved Linux integration, enterprise update controls, and reliability after waking from sleep.
- v26.7.1: Added the assistant builder as a beta preview for creating assistant plugins without coding; assistants can now keep running in the background; improved provider capability visibility and expert overrides, expanded enterprise controls for data source behavior and trusted assistant plugins, and made chats, assistants, and source links more reliable.
- v26.6.2: Expanded enterprise configuration options with chat defaults, custom introduction panels, trust settings for data security, and managed confidence levels; added auto-backups for app settings & the possibility to view managed profiles and chat templates.
- v26.6.1: Increased enterprise configuration capacity for large organizations, broader Flatpak deployment support, startup and Linux package diagnostics, chat search across all workspaces, improved workspace workflows, better model discovery for self-hosted llama.cpp providers, and fixes for profile and chat template updates, workspace naming, and startup behavior.
- v26.5.5: Released voice recording and transcription for all users; added support for multiple chats running at the same time, export options for profiles, chat templates, and ERI data sources, organization-managed ERI servers, and configurable request timeouts; upgraded the native runtime to Tauri v2.
- v26.4.1: Added support for the latest AI models, assistant plugins, a slide planner assistant, a prompt optimization assistant, math rendering in chats, and a configurable start page; released the document analysis assistant and improved enterprise deployment, chat performance, file attachments, and reliability across voice recording, logging, and provider validation.
 
</details>

## What is AI Studio?

![MindWork AI Studio - Home](documentation/Home.png)
![MindWork AI Studio - Assistants](documentation/Assistants.png)

MindWork AI Studio is a free desktop app for macOS, Windows, and Linux. It provides a unified user interface for interaction with Large Language Models (LLM). AI Studio also offers so-called assistants, where prompting is not necessary. You can think of AI Studio like an email program: you bring your own API key for the LLM of your choice and can then use these AI systems with AI Studio. Whether you want to use Google Gemini, OpenAI GPT-6, or even your own local AI models.

**Ready to get started 🤩?** [Download the appropriate setup for your operating system here](https://github.com/MindWorkAI/AI-Studio/wiki/Installing-AI-Studio).

**Key advantages:**
- **Free of charge**: The app is free to use, both for personal and commercial purposes.
- **Democratization of AI**: We want to contribute to the democratization of AI. MindWork AI Studio runs even on low-cost hardware, including computers around 100 € such as Raspberry Pi. This makes the app and its full feature set accessible to people and families with limited budgets. You can start with local LLMs or use affordable cloud models.
- **Independence**: You are not tied to any single provider. Instead, you can choose the providers that best suit your needs. Right now, we support:
  - [OpenAI](https://openai.com/) (GPT-6, GPT-5, o3, etc.)
  - [Perplexity](https://www.perplexity.ai/)
  - [Mistral](https://mistral.ai/)
  - [Anthropic](https://www.anthropic.com/) (Claude)
  - [Google Gemini](https://gemini.google.com)
  - [xAI](https://x.ai/) (Grok)
  - [DeepSeek](https://www.deepseek.com/en)
  - [Alibaba Cloud](https://www.alibabacloud.com) (Qwen)
  - [OpenRouter](https://openrouter.ai/)
  - [Hetzner](https://www.hetzner.com/ai/inference-api/) (inference API running open-weight models in the EU)
  - [IONOS](https://cloud.ionos.com/managed/ai-model-hub) (AI Model Hub running open-source models in Germany)
  - [LiteLLM](https://www.litellm.ai/) (an AI gateway you run yourself, in front of models from many providers)
  - [Requesty](https://www.requesty.ai/) (a hosted AI gateway from the UK, in front of models from many providers)
  - [Hugging Face](https://huggingface.co/) using their [inference providers](https://huggingface.co/docs/inference-providers/index) such as Cerebras, Nebius, Sambanova, Novita, Hyperbolic, Together AI, Fireworks, Hugging Face
  - Self-hosted models using [llama.cpp](https://github.com/ggerganov/llama.cpp), [ollama](https://github.com/ollama/ollama), [LM Studio](https://lmstudio.ai/), [vLLM](https://github.com/vllm-project/vllm), and [llmman](https://github.com/llmmanorg/llmman)
  - [Groq](https://groq.com/)
  - [Fireworks](https://fireworks.ai/)
  - For scientists and employees of research institutions, we also support [Helmholtz](https://helmholtz.cloud/services/?serviceID=d7d5c597-a2f6-4bd1-b71e-4d6499d98570) and [GWDG](https://gwdg.de/services/application-services/ai-services/) AI services. These are available through federated logins like eduGAIN to all 18 Helmholtz Centers, the Max Planck Society, and most German and many international universities.
- **Assistants**: You just want to quickly translate a text? AI Studio has so-called assistants for such and other tasks. No prompting is necessary when working with these assistants.
- **Tools**: AI models can use tools on their own, such as Web Search, Read Web Page, or Search Confluence. When you ask something a model cannot answer from what it knows, it looks it up and answers with the sources it used. You decide which tools a model may use, and you can watch it work.
- **Your own data**: The AI can answer from your own documents. Add folders and files from your computer, or your organization's data through [ERI](https://github.com/MindWorkAI/ERI), as data sources, and the AI searches them whenever a question calls for it and names the passages it used. AI Studio keeps the index on your computer, and you choose the embedding provider, including one you host yourself. As a prototype, the AI can also search and read your mailboxes. Both are preview features, which you enable in the app settings first.
- **Voice input**: Dictate your messages instead of typing them, and have your recordings as well as audio and video files transcribed. You choose the transcription provider, including one you host yourself.
- **Unrestricted usage**: Unlike services like ChatGPT, which impose limits after intensive use, MindWork AI Studio offers unlimited usage through the providers API.
- **Cost-effective**: You only pay for what you use, which can be cheaper than monthly subscription services like ChatGPT Plus, especially if used infrequently. But beware, here be dragons: For extremely intensive usage, the API costs can be significantly higher. Unfortunately, providers currently do not offer a way to display current costs in the app. Therefore, check your account with the respective provider to see how your costs are developing. When available, use prepaid and set a cost limit.
- **Privacy**: You can control which providers receive your data using the provider confidence settings. For example, you can set different protection levels for writing emails compared to general chats, etc. Additionally, most providers guarantee that they won't use your data to train new AI systems.
- **Enterprise IT**: Your IT department can manage AI Studio centrally: roll out providers, assistants, chat templates, and tools, set defaults, or lock settings for the whole organization. [Here's how it works.](https://github.com/MindWorkAI/AI-Studio/wiki/Enterprise-IT)
- **Flexibility**: Choose the provider and model best suited for your current task.
- **No bloatware**: The app requires minimal storage for installation and operates with low memory usage. Additionally, it has a minimal impact on system resources, which is beneficial for battery life.

## **Ready to get started 🤩?** [Download the appropriate setup for your operating system here](https://github.com/MindWorkAI/AI-Studio/wiki/Installing-AI-Studio).

<details>
    <summary>
    <h2 style="display:inline-block">
        Support the Project
    </h2>
    </summary>

Thank you for using MindWork AI Studio and considering supporting its development 😀. Your support helps keep the project alive and ensures continuous improvements and new features.

We offer various ways you can support the project:

- **Monthly Support**: By contributing a monthly amount, you can significantly help us maintain and develop the project. As a token of our appreciation, we will include your name or company logo in the app. While we cannot guarantee exclusive content at this time, we are working towards offering unique perks in the future.

- **One-Time Contributions**: Make a one-time donation and have your name or company logo included in the app as a gesture of our gratitude.

For companies, sponsoring MindWork AI Studio is not only a way to support innovation but also a valuable opportunity for public relations and marketing. Your company's name and logo will be featured prominently, showcasing your commitment to using cutting-edge AI tools and enhancing your reputation as an innovative enterprise. [Our sponsoring guide](documentation/Sponsoring.md) explains how it works, from delivering your logo to what sponsoring includes.

To view all available tiers, please visit our [GitHub Sponsors page](https://github.com/sponsors/MindWorkAI).
Your support, whether big or small, keeps the wheels turning and is deeply appreciated ❤️.

</details>

<details>
    <summary>
    <h2 style="display:inline-block">
        Planned Features
    </h2>
    </summary>

Here's an exciting look at some of the features we're planning to add to AI Studio in future releases:
- **Agent mode:** You'll hand larger tasks to the AI. It plans the steps, asks for your approval, and works through them with the tools you allow, e.g., across your documents, mailboxes, and the web.
- **Your own tools:** Developers and IT departments will be able to define their own tools as plugins, so the AI can use, for example, an internal database or a specialist application of your organization.
- **Notes and tasks:** You'll keep your notes and manage your tasks in AI Studio, together with the AI.
- **Useful assistants:** We'll develop more assistants for everyday tasks.
- **Writing mode:** We're integrating a writing mode to help you create extensive works, like comprehensive project proposals, tenders, or your next fantasy novel.
- **Voice control:** You can already dictate your messages. Next, we want the AI to answer with its voice (text-to-speech), and later on, to hold a natural conversation with you.
- **Content creation:** There will be an interface for AI Studio to create content in other apps. You could, for example, create blog posts directly on the target platform or add entries to an internal knowledge management tool. This requires development work by the tool developers.
- **Email monitoring:** You can already connect your mailboxes and let the AI search them in your chats, as a prototype. Next, the AI will watch your inboxes and notify you of important events, e.g., mails from certain senders or on certain topics.
- **Browser usage:** We're working on offering AI Studio features in your browser via a plugin, allowing, e.g., for spell-checking or text rewriting directly in the browser.

Stay tuned for more updates and enhancements to make MindWork AI Studio even more powerful and versatile 🤩.

If you're interested in learning more about future plans, check out our [roadmap](https://github.com/orgs/MindWorkAI/projects/2/views/3) and our [planning issues](https://github.com/MindWorkAI/Planning/issues).

</details>

<details>
    <summary>
    <h2 style="display:inline-block">
        Building
    </h2>
    </summary>

You want to know how to build MindWork AI Studio from source? [Check out the instructions here](documentation/Build.md).

Do you want to add or maintain model-driven tools? [Read the tool development guide here](documentation/Tools.md).

Do you want to teach AI Studio what a model can do? [Read the model capabilities guide here](documentation/Models.md).

</details>

<details>
    <summary>
    <h2 style="display:inline-block">
        Contributing
    </h2>
    </summary>

Would you like to contribute to AI Studio? We welcome pull requests. We build AI Studio with AI coding agents, and we recommend that you do the same. Please read our [contribution guidelines](CONTRIBUTING.md) before you start: they explain when to ask us first, what a pull request needs, and what you agree to when you submit one.

Did you find a security vulnerability? Please follow our [security policy](SECURITY.md) and never report it publicly. Everyone taking part in our community follows our [Code of Conduct](CODE_OF_CONDUCT.md).

</details>

<details>
    <summary>
    <h2 style="display:inline-block">
        Enterprise IT
    </h2>
    </summary>

Do you want to manage AI Studio centrally from your IT department? Yes, that’s possible. [Here’s how it works.](https://github.com/MindWorkAI/AI-Studio/wiki/Enterprise-IT)

</details>

<details>
    <summary>
    <h2 style="display:inline-block">
        License
    </h2>
    </summary>

MindWork AI Studio is licensed under the `FSL-1.1-MIT` license (functional source license). Here’s a simple rundown of what that means for you:
- **Permitted Use**: Feel free to use, copy, modify, and share the software for your own projects, educational purposes, research, or even in professional services. The key is to use it in a way that doesn't compete with our offerings.
- **Competing Use**: Our only request is that you don't create commercial products or services that replace or compete with MindWork AI Studio or any of our other offerings.
- **No Warranties**: The software is provided "as is", without any promises from us about it working perfectly for your needs. While we strive to make it great, we can't guarantee it will be free of bugs or issues.
- **Future License**: Good news! The license for each release of MindWork AI Studio will automatically convert to an MIT license two years from its release date. This makes it even easier for you to use the software in the future.

Contributions from outside the core team are licensed to us under the MIT License, see our [contribution guidelines](CONTRIBUTING.md#licensing-of-your-contribution) and the [NOTICE](NOTICE.md) file.

For more details, refer to the [LICENSE](LICENSE.md) file. This license structure ensures you have plenty of freedom to use and enjoy the software while protecting our work.

</details>

<details>
    <summary>
    <h2 style="display:inline-block">
        Trademarks
    </h2>
    </summary>

The license above covers our own software. It says nothing about the trademarks of other companies, so here is where AI Studio stands on those.

AI Studio ships the logos of the AI providers it supports and shows them next to the matching provider entry, so you can see at a glance which service a provider connects to. All product names, logos, and trademarks are the property of their respective owners. Their use here identifies compatible services and implies no endorsement, sponsorship, or business relationship between MindWork AI Studio and these companies.

Some of these logos come from the [Simple Icons](https://github.com/simple-icons/simple-icons) project, which publishes them under [CC0-1.0](https://github.com/simple-icons/simple-icons/blob/16.21.0/LICENSE.md); the trademarks themselves are not part of that release. The remaining ones were taken from the official brand resources of the respective provider. The source of every single file is documented in [the provider icon notes](app/MindWork%20AI%20Studio/wwwroot/images/provider-icons/README.md). All logos ship with AI Studio and are loaded from your device, so showing one never sends a request to the provider.

Organizations can replace these logos with their own icons through a configuration plugin. When an organization does so, it is responsible for holding the rights to the icons it provides.

</details>
