# SDK .NET da Assinafy

*Português · [Read in English](README.en.md)*

Cliente .NET tipado para a [API Assinafy](https://api.assinafy.com.br/v1/docs): documentos,
contratos, templates, signatários, assignments, assinatura, tags, campos, webhooks, contas,
usuários e OAuth 2.1. Requer `net10.0` (.NET 10 LTS) e não tem dependências NuGet. Autentique com
chave de API ou token OAuth; login, senha e chaves de API ficam no app Assinafy. A referência completa está em
[docs/API.md](docs/API.md#sdk-method-index).

## Instalação

```bash
dotnet add package Assinafy.Sdk --version 3.7.0
```

## Cliente e credenciais

```csharp
using Assinafy.Sdk;
using Assinafy.Sdk.Models;

using var client = new AssinafyClient(new AssinafyClientOptions
{
    ApiKey = Environment.GetEnvironmentVariable("ASSINAFY_API_KEY"),
    AccountId = Environment.GetEnvironmentVariable("ASSINAFY_ACCOUNT_ID"),
});
```

Use uma chave de API somente no servidor e somente para sua própria workspace. Para uma workspace
conectada por OAuth, informe `Token` em vez de `ApiKey`; os dois são mutuamente exclusivos. Nunca
inclua uma chave de API em aplicativo móvel, navegador, repositório ou log. `BaseUrl` aceita apenas
HTTPS e o caminho `/v1`. Reutilize um `AssinafyClient`: ele é thread-safe e mantém o pool HTTP.
Resultados com credenciais ou links bearer ocultam esses valores em `ToString()`.
Se fornecer um `HttpClient`, construa o handler com `AssinafyClient.CreatePrimaryHandler()` para
desativar cookies e redirecionamentos, mantenha `BaseAddress` igual a `BaseUrl` e seja o dono do
tempo de vida do transporte. Credenciais são anexadas por requisição, nunca aos headers padrão.

Respostas REST usam `{ status, message, data }`; o SDK devolve `data` tipado. Token, perfil OAuth e descoberta
usam JSON plano. A revogação aceita o envelope da API ou uma resposta vazia.
Para repetir com segurança uma criação de resultado incerto, informe `IdempotencyKey` ao criar contas,
contatos, tags, equipes, campos, assignments, envelopes e documentos de templates, ou no upload com
`Documents.UploadWithOptionsAsync`. Use uma chave nova por criação. O SDK a envia por operação e a rejeita nos headers padrão.
Listas paginadas retornam `PaginatedResult<T>`. Todo método aceita `CancellationToken`. O SDK não repete chamadas; somente `Documents.WaitUntilReadyAsync` trata `404`, `429` e `5xx` como transitórios.

## Fluxo completo de assinatura

1. Autentique a workspace com chave de API ou token OAuth.
2. Envie PDF, DOC, DOCX ou ODT (até 25 MB/2000 páginas) e aguarde `metadata_ready`; office vira PDF.
3. Crie ou reutilize signatários (`Signers.FindByEmailAsync`; o e-mail é único) e estime custo/créditos.
4. Crie o assignment. Se houver aprovadores, todos precisam aprovar antes da primeira etapa de assinatura.
5. O signatário confirma dados e termos, conclui a verificação e assina.
6. Se houver revisão biométrica, decida-a; a certificação aguarda todas as aprovações.
7. Receba `document_ready` ou consulte até `certificated`, então baixe o artefato.

```csharp
await using var pdf = File.OpenRead("contrato.pdf");
var documento = await client.Documents.UploadAsync(pdf, "contrato.pdf");
documento = await client.Documents.WaitUntilReadyAsync(documento.Id);

var signatario = await client.Signers.FindByEmailAsync("joao@example.com")
    ?? await client.Signers.CreateAsync(new CreateSignerRequest
{
    FullName = "João da Silva",
    Email = "joao@example.com",
});

var pedido = new CreateAssignmentRequest
{
    Method = AssignmentMethods.Virtual,
    MaxTotalCredits = 0, // recusa qualquer cobrança de créditos
    Message = "Revise e assine.",
    Signers =
    [
        new SignerRef
        {
            Id = signatario.Id,
            VerificationMethod = SignerChannels.Email,
            NotificationMethods = [SignerChannels.Email],
        },
    ],
};

var custo = await client.Assignments.EstimateCostAsync(documento.Id, pedido);
if (!custo.HasSufficientResources || custo.TotalCredits > 0)
    throw new InvalidOperationException(custo.BlockingReason ?? "Custo acima do limite.");

var assignment = await client.Assignments.CreateAsync(documento.Id, pedido);
```

Após o evento `document_ready`, confirme o estado e baixe o PDF certificado com o ID salvo.

```csharp
var concluido = await client.Documents.GetAsync(documento.Id);
if (concluido.Status == "certificated")
{
    var arquivo = await client.Documents.DownloadAsync(concluido.Id);
    await File.WriteAllBytesAsync("contrato-assinado.pdf", arquivo);
}
```

`AssignmentMethods.Virtual` cobre assinatura remota; `Collect` exige `Entries` com campos e `DisplaySettings`.
No envio imediato com `Collect`, os campos identificam os signatários. Cada signatário listado deve
ter um campo. Para estimar e agendar, informe `Signers`. Use `ExpiresAt` (data ou instante ISO 8601)
ou `ExpiresAtUnixSeconds` (zero para nenhum vencimento). As mesmas opções estão disponíveis em
`CreateDocumentFromTemplateOptions`. Para alterar o prazo, use `Assignments.ResetExpirationAsync`
ou `ResetExpirationUnixSecondsAsync`. Envie `null` no primeiro ou zero no segundo para removê-lo.
Após um erro 503 nessa operação, consulte o prazo salvo antes de tentar outra alteração.
`UploadAndRequestSignaturesAsync` oferece o mesmo fluxo e reutiliza o contato com o mesmo e-mail (dados
divergentes geram `ValidationException`). O helper valida os campos de `EntriesFactory` antes do upload, quando
os IDs das páginas ainda não existem: se precisar deles, envie, aguarde e use `Assignments.CreateAsync`.
Se outra etapa falhar, os recursos já criados permanecem.

Para assinar em duas qualidades, repita o mesmo ID com dois valores explícitos e distintos de
`SignerRef.SignAs` (por exemplo, `Sign` e `Witness`). Mantenha os mesmos canais, etapa e opção
`Embedded` nas duas entradas e use ambas na estimativa. O contato recebe um convite e assina uma
vez. Em `Collect`, atribua cada campo a uma das duas qualidades com `AssignmentEntryField.SignAs`
e reserve ao menos um campo para cada uma. `TemplateSigner.SignAs` define a qualidade por papel
e `EnvelopeSignerRequest.SignAs` vale também nos documentos adicionados depois.

### Privacidade e imagem de assinatura

`HideSigners = true` oculta os signatários uns dos outros (planos pagos, sem `DigitalCertificate`) e
`HideSignerCount = true` oculta também a quantidade. `RequireSignatureImage = true` só permite assinar
com uma imagem de assinatura salva. As três opções valem para assignments, agendamentos, envelopes,
templates e o fluxo de envio, e só podem ser definidas na criação. Em `Collect`,
`AssignmentEntryField.FieldName` e `FieldRequired` mudam o nome e a obrigatoriedade de um campo
somente naquele documento.

### Aprovação, transferência e substituição

Em planos pagos, use `Approvers` com contatos distintos (`AssignmentApprover.Id` e
`VerificationMethod` igual a `Email` ou `Whatsapp`). Mantenha pelo menos um signatário.
Envie as mesmas opções na estimativa e na criação. Após a verificação, consulte
`Signing.GetWorkflowAsync`. Para o papel `approver`, use `Signing.ApproveAsync` após a revisão
ou `Signing.DeclineAsync` com o motivo. Aprovar não assina o documento.

`AllowHandoff` permite ao signatário verificado por e-mail ou WhatsApp transferir os documentos
pendentes uma vez, inclusive em envelopes. Se `Handoff` estiver disponível, use `Signing.HandoffAsync`
com os IDs na ordem recebida, nome, motivo e contato nos canais originais. Os links pendentes
anteriores expiram. A cobrança segue os canais originais. Para trocar o signatário pela workspace,
consulte `Assignments.GetReplacementPreviewAsync` e passe os IDs, o novo contato, o motivo e
`MaxTotalCredits` a `ReplaceSignerAsync`. Em caso de 409, consulte novamente antes de decidir.

### Campos para coleta

Crie campos com `Fields.CreateAsync` e altere apenas as propriedades desejadas com `UpdateAsync`.
`IsActive` controla novas colocações e `IsRequired` exige preenchimento. Para `Type = "choice"`,
defina `Choices` com 2 a 20 textos distintos e `Display` como `menu` ou `radio`. Use as opções do
item recebido pelo signatário. Alterar a definição só muda as opções dos próximos envios.
Em `SignAssignmentValue`, use `Value` para texto ou opção exata, `CheckboxValue` para booleanos
e `NumberValue` para números. Marque caixas obrigatórias com `true`. Em itens opcionais vazios,
omita os três valores. Para validar antes de assinar, use `Fields.ValidateAsync` com o código do
signatário ou `ValidateAsWorkspaceAsync` com a credencial da conta.

## Verificação, notificação e assinatura

Cada signatário usa exatamente um canal de notificação (`Email` ou `Whatsapp`). Email e WhatsApp
validam um OTP. `DigitalCertificate` e `IdDocumentFaceMatchBasic` usam um desses canais apenas para
notificar; sempre chame `Assignments.EstimateCostAsync`, pois plano e créditos podem bloquear o pedido.
Nos planos elegíveis, assignments e envelopes aceitam lembretes por e-mail com
`ReminderCadences.Daily` ou `Weekly`. Cada envio tem custo de lembrete manual.
O signatário pode interrompê-los com `Signers.StopRemindersAsync`.

| `VerificationMethod` | Fluxo |
|---|---|
| `SignerChannels.Email` | OTP enviado por email |
| `SignerChannels.Whatsapp` | OTP por WhatsApp; exige plano habilitado |
| `SignerChannels.IdDocumentFaceMatchBasic` | CPF, documento, face, prova de vida e possível revisão |
| `SignerChannels.DigitalCertificate` | Certificado ICP-Brasil A1/A3 via Web PKI; assignment `virtual` |

Rotas do signatário recebem somente `signerAccessCode`; a credencial da workspace nunca é enviada.
Antes da verificação, `Signers.SetLanguageAsync(codigo, "en")` salva o idioma da página e das mensagens
na workspace. A API aceita `pt-BR` e `en` e normaliza variantes regionais.
Confirme dados/termos com `Signers.ConfirmDataAsync`. No fluxo com OTP, valide o código com
`Signers.VerifyAsync` antes de abrir o documento com `Signing.GetAsync`. Em `collect`, salve as imagens de
assinatura e rubrica antes de assinar. Envie os valores com `Signing.SignAsync` (campos em `collect`, lista vazia em
`virtual`). `Signing.DeclineAsync` registra a recusa. Código ausente ou vazio falha antes da rede.

Para exigir rolagem até o fim, defina `RequireScrollToEnd` ao criar ou agendar o assignment.
Na página de assinatura, use `Signing.GetWithOptionsAsync` com `ExpandRequireScrollToEnd = true`.
Se `RequireScrollToEnd` for verdadeiro, habilite a assinatura só após a rolagem. Envie
`scrolledToEnd: true` em `SignWithScrollAsync`, `SignMultipleWithScrollAsync` (todos os documentos)
ou `CompleteCertificateWithScrollAsync`. Sem essa declaração, a API retorna `400 ScrollToEndRequired`.

Em `SigningUrls`, o link de e-mail permite solicitar outro convite e não dá acesso ao documento.
WhatsApp e assinatura incorporada retornam URL nula. Os eventos `signature_request_delivered`
e `signature_request_opened` indicam entrega e abertura. Uma abertura não comprova assinatura.

Na biometria, obtenha consentimento explícito antes de `Signing.StartIdentityVerificationAsync`. Abra a URL completa, inclusive o fragmento, sem log ou
armazenamento no navegador. `InReview` permite assinar, mas mantém o documento em
`pending_identity_review`; leia a evidência somente durante a revisão e decida com
`Assignments.DecideIdentityReviewAsync`. Rejeitar cancela o documento. Evidências e decisões exigem chave de API ou sessão de usuário; OAuth só lê o resumo.

No certificado, cadastre CPF/CNPJ pela workspace, confirme dados/termos, chame `Signing.StartCertificateAsync`, assine o token
no navegador/dispositivo com Web PKI e envie-o a `Signing.CompleteCertificateAsync`. Essas duas
rotas existem somente em produção. O artefato `pades` existe quando a assinatura o gerou; `bundle`
é ZIP. Email, WhatsApp, biometria e certificado A1/A3 são suportados em produção.

## OAuth 2.1

Use OAuth para conectar workspaces de outras pessoas. Gere `state` e um par PKCE S256 novo com
`OAuthResource.CreateState()` e `CreatePkcePair()`, monte a URL com `BuildAuthorizationUrl` e abra-a
como navegação completa. Registre o retorno HTTPS exato, sem fragmento. No retorno, valide `state` e `iss`, trate `error`, consuma o código uma vez
com `OAuth.ExchangeCodeAsync` e confira os escopos concedidos. Aplicativos públicos/móveis omitem
`ClientSecret`; confidenciais o guardam somente no servidor.

Solicite `offline_access` para receber refresh token. Cada `RefreshTokenAsync` devolve um novo token
e aposenta o anterior: serialize renovações por conexão e persista o resultado atomicamente antes
de continuar. Nunca repita token/revogação automaticamente. Crie um novo `AssinafyClient` com o
novo access token. Ao desconectar, chame `OAuth.RevokeAsync`. Se faltar permissão, confira
`OAuthException.Scope` ou, sem o cabeçalho, `ApiException.Code == "InsufficientScope"` e
`ApiMessage`. Para listar agendamentos, peça `documents:read` e `documents:write`. Para criar ou
estimar documentos de templates, peça `templates:write`. O escopo `account:write` não é concedido.

## Webhooks

Crie endpoints com `Webhooks.CreateEndpointAsync`; ative `SigningEnabled` e armazene o `Secret`
retornado. OAuth não pode reler o segredo; `RotateEndpointSecretAsync` o substitui imediatamente.
`RotateEndpointSecretWithOptionsAsync(id, true)` mantém o anterior por 24 horas; `TestEndpointAsync` envia um teste.
Verifique cada entrega sobre o corpo bruto antes de desserializar:

```csharp
using Assinafy.Sdk.Webhooks;

var segredo = Environment.GetEnvironmentVariable("ASSINAFY_WEBHOOK_SECRET")!;
var webhookId = "example-webhook-id";
var webhookTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
var webhookSignature = "v1,ZXhhbXBsZQ==";
var corpoBruto = "{}";
var valido = WebhookSignature.Verify(
    segredo,
    webhookId,
    webhookTimestamp,
    webhookSignature,
    corpoBruto);
```

Em atualizações, vencimentos, renovações e rescisões de contratos, `payload.changes` informa
os valores `from` e `to` por campo. O corpo é `WebhookEvent`, não o envelope REST. Deduplique pelo `webhook-id`, responda `2xx` rápido e
processe de forma idempotente. Há até seis tentativas, aproximadamente dez minutos entre elas; dez
falhas consecutivas pausam o endpoint. Objetos excluídos mantêm o estado da exclusão e relações
vazias; sujeitos excluídos trazem apenas `type`. Veja o
[catálogo de eventos](docs/API.md#webhook-payloads).

## Envelopes, assinatura incorporada e cópias

`Envelopes` reúne até 20 PDFs: envie/aguarde cada arquivo, estime com `EstimateCostAsync` e crie com
`CreateAsync`, uma chave de idempotência e `MaxTotalCredits`. Um envelope consome uma unidade
da franquia mesmo sem custo em créditos. Cada documento mantém seu próprio estado de assinatura.
Para iframe, registre origem com `Embed.AddOriginAsync`, use `Embedded = true` no signatário e abra a URL
retornada por `Embed.CreateSessionAsync`. Gere a sessão no servidor a cada abertura. Ela vale
cinco minutos e só pode ser usada uma vez. Nunca registre a URL. Requer o recurso Embed.
O original exige `Signing.DownloadOriginalAsync` e código; cópias certificadas usam `DownloadCertifiedCopyAsync`
com o token de 64 caracteres hexadecimais minúsculos da mensagem. Use `pades: true` para PAdES
(404 se não existir). O acesso normal termina 30 minutos após a conclusão do signatário em todos
os documentos dele. Depois disso, consulte o estado e use `SendCertifiedCopyAsync` para nova entrega.
O [guia completo](README.en.md) cobre cancelamento, notificações, preferências push e payloads.

Em planos pagos ou contratos ativos, `ScheduledSends` agenda assignments e envelopes. `SignerRef.SignAs` usa `SignerCapacities`. `Documents.CancelAsync`
cancela um documento pendente e o mantém. `Documents.SetWatchersAsync` define observadores e `Assignments.GetNotificationHistoryAsync`
lê entrega/abertura. Veja o [guia inglês](README.en.md#scheduled-sends-watchers-and-delivery-status) e os [payloads](docs/API.md).

## Equipes e identidade da workspace

Consulte `Accounts.GetUsageAsync` para ler `Type`, `Features` e saldos. O proprietário consulta e
salva os dados cadastrais com `Accounts.GetIdentityAsync` e `UpdateIdentityAsync` usando chave de API.
No primeiro envio, informe nome, CPF/CNPJ, telefone, e-mail e endereço com rua, número, bairro e CEP.

Liste equipes com `Teams.ListAsync` (`teams:read`). Proprietários gerenciam equipes e membros com
`teams:write`. Para restringir o acesso desde a criação, use `Documents.UploadToTeamAsync` ou
`TeamId` nas opções do template ou do fluxo de envio. `Documents.SetTeamAsync` muda a equipe de
um documento avulso. Para um envelope inteiro, use `Envelopes.SetTeamAsync`. Somente proprietários
podem passar `null` para tornar os documentos visíveis a toda a workspace.
Use `Templates.SetTeamAsync` (`templates:write`) para mover um modelo. Todos os membros da
equipe veem o modelo, inclusive em equipes `sender`. Os próximos documentos herdam a equipe.
`Teams.MoveAsync` inclui os modelos e devolve a contagem em `Templates`. Na listagem de modelos,
combine `search`, `status`, `tags`, `sort`, `page` e `per-page`.
Veja [visibilidade e permissões](README.en.md#teams-and-workspace-identity).

## Retenção e acompanhamento

Em planos elegíveis, o proprietário consulta `Accounts.GetDocumentRetentionAsync` e define o prazo
com `SetDocumentRetentionAsync` (`P3M`, `P6M`, `P12M`, `P24M` ou `P60M`). O prazo vale também
para documentos já encerrados. A API avisa os proprietários sete dias antes de ocultá-los.
Consulte `Documents.GetRetentionAsync` e use `KeepAsync` para preservar um documento.
Desativar com `null` não recupera os ocultos. Use `Accounts.ListHiddenDocumentsAsync` e
`RestoreHiddenDocumentAsync` antes da eliminação, prevista para 30 dias após a ocultação.
Após a eliminação, a cópia retorna 410 e a verificação por hash informa `ErasedAt`.

Em `Documents.SearchWithOptionsAsync`, use `expand=awaiting_certification` para ler
`AwaitingCertification`. Em `Signing.ListDocumentsAsync`, `IsReadable` indica se o código
satisfaz os requisitos de verificação. Configure avisos de uso do plano Free em
`Users.UpdateNotificationPreferencesAsync` com `PlanLimitNear` e `PlanLimitReached`.

## Contratos

Após o upload, use `Contracts.SetAsync` para definir os termos. Isso não inicia a assinatura.
Leia com `Contracts.GetAsync` e envie o `updated_at` recebido nas alterações. Se receber
`409 ContractChanged`, leia novamente antes de decidir o que alterar.

Para um aditivo, envie outro documento e use `SetAsync` nele com `parent_document_id`,
`relation_type` e os termos que mudam. Siga o fluxo de assinatura. A certificação aplica o
aditivo. Consulte `GetRelatedAsync` e verifique `ApplyError` se ele continuar pendente.
Para renovar diretamente, passe o `term` atual ou uma nova data final a `RenewAsync`.
Use `TerminateAsync` para encerrar o contrato. Veja [exemplos](README.en.md#contract-lifecycle-management).

## Outros recursos e erros

Para marcar um documento, passe nomes de tags, não IDs, a `Tags.AddToDocumentAsync` ou
`SetForDocumentAsync`. Nomes novos são criados. Use `Tags.ListExpandedAsync("in_use,documents_count,templates_count,default_for_templates_count")`
para consultar o uso de tags. Os dois primeiros campos exigem acesso a todas as equipes.
As contagens de modelos incluem apenas os visíveis. `Accounts.UploadLogoWithResultAsync` retorna
tipo de mídia, versão e data de atualização. `Users.GetSelfAsync` informa `IsMfaEnabled` e `Accounts`.
O proprietário pode exigir dois fatores nos aplicativos da Assinafy com `Accounts.UpdateAsync`
e `RequireMfa = true`. Ative primeiro na própria conta para evitar `409 OwnerMfaRequired`.
A política não afeta chaves de API nem tokens OAuth de terceiros.
A matriz de 175 operações, payloads completos, OAuth, webhooks e as
rotas adicionais de templates/certificado estão em [docs/API.md](docs/API.md).

Todas as falhas do SDK derivam de `AssinafyException`: `ValidationException`, `ApiException`,
`OAuthException`, `NetworkException` e `SerializationException`. `ApiException` preserva detalhes, o
`Code` da API (`DocumentClosed`, `FreePlanEmailLimit`...) e limites (`RetryAfter`, `RateLimitLimit`,
`RateLimitRemaining`, `RateLimitReset`). Argumentos e cancelamento mantêm as exceções padrão do .NET.

## Desenvolvimento

```bash
dotnet build
dotnet test
dotnet pack src/Assinafy.Sdk/Assinafy.Sdk.csproj -c Release -o ./artifacts
```

Testes de integração usam somente o sandbox e se ignoram sem configuração. Consulte [README.en.md](README.en.md)
para a referência por recurso, [docs/API.md](docs/API.md) para contratos HTTP completos, [CHANGELOG.md](CHANGELOG.md) para versões e [SECURITY.md](SECURITY.md) para segurança.
