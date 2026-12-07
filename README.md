# Chat with your data using vLLM, .NET, and Aspire

This sample is the companion to the .NET Blog post on running open models with vLLM. It starts from the
[AI Chat Web App template](https://learn.microsoft.com/dotnet/ai/quickstarts/ai-templates) and swaps the model
provider for [vLLM](https://docs.vllm.ai/), an open source, high-throughput inference server for open models from
Hugging Face.

The app has three parts, all orchestrated by Aspire:

| Resource | What it runs | Used for |
| --- | --- | --- |
| `vllm` | vLLM with a vision-language model (`Qwen/Qwen3-VL-8B-Instruct` on GPU, `Qwen/Qwen3-VL-2B-Instruct` on CPU) | Chat, tool calling, and reading PDF pages as images |
| `vllm-embeddings` | vLLM (CPU image) with `Qwen/Qwen3-Embedding-0.6B` | Embeddings for semantic search |
| `aichatweb-app` | The Blazor chat app | UI, document ingestion, retrieval-augmented chat |

```mermaid
flowchart LR
  W[aichatweb-app] -- "CommunityToolkit.Aspire.VLLM (IChatClient)" --> V1[vllm: vision-language model]
  W -- "DocumentExtractionClient (vision model reads page images)" --> V1
  W -- "Aspire.OpenAI (IEmbeddingGenerator)" --> V2[vllm-embeddings]
```

## Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/download)
- [Aspire CLI](https://aspire.dev/get-started/install-cli/) 17.0 or later
- A container runtime, such as [Docker Desktop](https://www.docker.com/products/docker-desktop/) or Podman
- Optional: an NVIDIA GPU with recent drivers and the NVIDIA Container Toolkit, for fast local inference
- For deployment: an Azure subscription with
  [serverless GPU quota for Azure Container Apps](https://learn.microsoft.com/azure/container-apps/gpu-serverless-overview)

## Run locally

On a machine without an NVIDIA GPU, the app uses the vLLM CPU image and a small vision model. It works, but it's slow.
The first run downloads several GB of model weights, which are cached in a Docker volume for later runs.

```bash
aspire run
```

With an NVIDIA GPU:

```bash
aspire run -- --VLLM:Device gpu
```

Open the Aspire dashboard, wait for both vLLM servers to become healthy, then open the `aichatweb-app` endpoint.
Documents in `VllmChat.Web/wwwroot/Data` are ingested the first time you ask a question. Each PDF page is rendered to
an image and transcribed by the vision model, then every chunk is embedded, so the first answer takes a few minutes.

On CPU, expect it to be much slower. On a 16-core Xeon with no GPU and the weights already cached, both vLLM servers
took 10 to 15 minutes to become healthy, and the chat model generated 1 to 2 tokens per second. The first answer,
including ingestion, took about 15 minutes.

> [!NOTE]
> On CPU, transcribing one PDF page takes longer than the vLLM client's default 100-second HTTP timeout, so the scanned
> PDF fails to ingest and only the Markdown document is searchable. Use a GPU to chat with the PDF.

### Configuration

| Setting | Default | Description |
| --- | --- | --- |
| `VLLM:Device` | `cpu` (run), `gpu` (publish) | Use the GPU image and `--gpus all` |
| `VLLM:ChatModel` | See table above | Any Hugging Face vision-language model that vLLM supports |
| `VLLM:EmbeddingModel` | `Qwen/Qwen3-Embedding-0.6B` | Change `IngestedChunk.VectorDimensions` to match |
| `VLLM:MaxModelLength` | `16384` | Context window passed to `--max-model-len` |
| `VLLM:AcaGpuProfile` | `Consumption-GPU-NC24-A100` | Azure Container Apps serverless GPU profile |
| `VLLM:MinReplicas` | `0` | Minimum GPU replicas in Azure. `0` scales to zero when idle; `1` keeps the model warm |
| `Azure:UseVirtualNetwork` | `false` | Put the Container Apps environment in a virtual network |
| `Parameters:hf-token` | Not set | Optional Hugging Face token, passed to vLLM as `HF_TOKEN` (a secret in Azure) |

## Deploy to Azure Container Apps

`aspire deploy` provisions an Azure Container Registry, a Container Apps environment with a serverless GPU workload
profile, and the three apps. It also builds and pushes the web app image.

```bash
az login
aspire deploy
```

The CLI prompts for a subscription, location, and resource group. Choose a
[region that supports serverless GPUs](https://learn.microsoft.com/azure/container-apps/gpu-serverless-overview#supported-regions).

If your organization requires Container Apps environments to use a virtual network, set
`Azure__UseVirtualNetwork=true` before deploying.

vLLM downloads the model from Hugging Face every time a GPU replica starts. Hugging Face throttles anonymous downloads,
and in one test the 16 GB download from Azure slowed to under 2 MB/s, so vLLM never became ready. To download with
your [Hugging Face access token](https://huggingface.co/docs/hub/security-tokens), set it as an environment variable
before deploying:

```bash
env 'Parameters__hf-token=<your-token>' aspire deploy
```

In PowerShell, run `${env:Parameters__hf-token} = '<your-token>'` before `aspire deploy`. `aspire deploy` runs the AppHost in the
`Production` environment, which doesn't load user secrets, so a token set with `dotnet user-secrets` only applies to
`aspire run`.

The vLLM GPU app scales to zero after 15 minutes without traffic. The first request after an idle period wakes it up
and waits for a GPU, the image pull, the model download, and model load. On an A100 that took about six minutes. The
request didn't fail because the OpenAI client inside the vLLM integration retries timed-out requests (4 attempts of 100 seconds).
To keep the model warm, deploy with `VLLM__MinReplicas=1`. A warm GPU replica bills for every second it runs.

The AppHost sets the Container Apps scale `CooldownPeriod` to 15 minutes. Don't lower it below the model's startup
time. With the default of 5 minutes, a new revision scales back to zero before vLLM finishes loading, and it never
becomes ready. The cooldown counts from the last request (or from when the revision starts, if no request arrives), not
from when vLLM is ready. If startup might take longer than 15 minutes, for example without a Hugging Face token, deploy
with `VLLM__MinReplicas=1` or raise `CooldownPeriod` in the AppHost.

## Clean up

```bash
az group delete --name <your-resource-group>
```

## Packages

- [CommunityToolkit.Aspire.Hosting.VLLM](https://www.nuget.org/packages/CommunityToolkit.Aspire.Hosting.VLLM)
- [CommunityToolkit.Aspire.VLLM](https://www.nuget.org/packages/CommunityToolkit.Aspire.VLLM)
- [Microsoft.Extensions.DocumentExtraction](https://www.nuget.org/packages/Microsoft.Extensions.DocumentExtraction)
- [CommunityToolkit.DocumentExtraction.VisionLanguageModel](https://www.nuget.org/packages/CommunityToolkit.DocumentExtraction.VisionLanguageModel)

## License

This sample is licensed under the [MIT License](LICENSE). It's based on the AI Chat Web App template, and the files in `VllmChat.Web/wwwroot/Data` and `VllmChat.Web/wwwroot/lib` come from that template.
