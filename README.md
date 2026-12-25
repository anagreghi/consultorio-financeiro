# Consultório Financeiro

Sistema web de **controle financeiro e registro de atendimentos** para uma psicóloga autônoma, no computador e no
celular. Uso individual: uma única usuária.

**Situação:** fase 6 de 7. Já funcionam o login com passkey ou senha, a troca de senha, o controle das sessões de
acesso, o cadastro de pacientes, os valores dos convênios com reajuste por data, o registro de sessões, com faltas e
guias, os recebimentos, o painel e a importação e a exportação do Excel. Backup, LGPD e publicação entram na fase 7.

## Tecnologias

C# · .NET 10 · ASP.NET Core Minimal APIs · Blazor WebAssembly · EF Core com SQLite · ClosedXML · WebAuthn/FIDO2 (Fido2) ·
Argon2id (libsodium) · xUnit · Docker · GitHub Actions

## Estrutura

```
src/ConsultorioFinanceiro.Api/        API, banco e login; também entrega o site
src/ConsultorioFinanceiro.Web/        telas (Blazor WebAssembly)
src/ConsultorioFinanceiro.Contratos/  pedidos e respostas usados pelos dois lados
tests/ConsultorioFinanceiro.Tests/    testes de integração, com banco isolado e relógio fixo
```

## Rodar no computador

Requer o [.NET SDK 10](https://dotnet.microsoft.com/download). No primeiro uso, defina a conta inicial (a senha
precisa ter de 15 a 128 caracteres):

```powershell
# PowerShell
$env:Acesso__UsuarioInicial = "seu-usuario"
$env:Acesso__SenhaInicial = "uma-senha-provisoria"
dotnet run --project src/ConsultorioFinanceiro.Api
```

```bash
# Linux e macOS
Acesso__UsuarioInicial="seu-usuario" Acesso__SenhaInicial="uma-senha-provisoria" \
  dotnet run --project src/ConsultorioFinanceiro.Api
```

Abra http://localhost:5200 e entre. O sistema pede a troca da senha no primeiro acesso. Depois disso as duas variáveis
não são mais usadas e podem ser removidas. Em **Conta**, cadastre uma passkey: daí em diante, use "Entrar com
passkey". O perfil de desenvolvimento (`launchSettings.json`) já configura as passkeys para `localhost:5200`. A
documentação da API fica em `/docs`, só no ambiente de desenvolvimento.

O banco e as chaves do login ficam em `src/ConsultorioFinanceiro.Api/dados`, fora do git.

## Testes

```bash
dotnet test
```

O que foi conferido com o sistema rodando, a cada fase, está em [docs/homologacao.md](docs/homologacao.md).

## Rodar com Docker

```bash
docker build -t consultorio-financeiro .
docker run -p 8080:8080 -v consultorio-dados:/data \
  -e ASPNETCORE_ENVIRONMENT=Development \
  -e Acesso__UsuarioInicial=seu-usuario -e Acesso__SenhaInicial=uma-senha-provisoria \
  -e Passkeys__RpId=localhost -e Passkeys__Origens__0=http://localhost:8080 \
  consultorio-financeiro
```

Abra http://localhost:8080. `Development` é só para testar no próprio computador, sem HTTPS: em produção não o use,
porque fora dele o login só funciona por HTTPS.

## Regras de valor

- Dinheiro em centavos e percentual em centésimos (8% = 800), sempre inteiros. O desconto é calculado e arredondado em um
  só lugar: `CalculoDeValor`, no projeto `Contratos`
- O valor do convênio vem da tabela, conforme a data. Nas outras modalidades, vem do cadastro do paciente
- Reajuste cria um valor novo com data de início e nunca edita o anterior. Só o mais recente pode ser desfeito
- A sessão guarda uma cópia do valor e do percentual do dia: reajuste ou mudança no cadastro não altera o que já foi
  registrado. Mudar a data ou o tipo de uma sessão de convênio busca o valor da nova data
- Faltas, valor zero e estados da guia ficam em `RegrasDeSessao`, no projeto `Contratos`
- Cada sessão com valor e cada parcela de avaliação vira uma cobrança. Pendente, paga em parte, paga e em atraso são
  calculados a partir dos pagamentos e do vencimento, nunca gravados
- A competência é o mês do atendimento, ou o do vencimento, no caso da parcela. A data do recebimento é outro campo
- O vencimento padrão fica em `RegrasDeCobranca`, no projeto `Contratos`: mês seguinte, no dia combinado ou no último
- Um recebimento pode pagar várias cobranças. O que sobra é crédito de quem pagou
- No painel, a produção conta no mês do atendimento, ou do vencimento, no caso da parcela de avaliação. O recebido conta no
  dia em que o dinheiro entrou, e o crédito ainda não usado fica na modalidade de quem pagou. Pendente e em atraso são vistos
  de hoje e não se sobrepõem. O banco soma por mês e modalidade; `Painel` monta os quadros
- "Hoje" segue o fuso `America/Sao_Paulo`, em `Calendario`

## Planilhas do Excel

Em **Conta > Importar ou exportar**. Só arquivos .xlsx, de até 5 MB e 20.000 linhas. Leitura e escrita usam o
[ClosedXML](https://github.com/ClosedXML/ClosedXML) (licença MIT), só em `Planilhas/`.

- **Importar** pacientes e depois sessões, com escolha da aba, da linha dos títulos e das colunas. O sistema sugere as
  colunas pelos títulos (`CamposDaImportacao`)
- A prévia confere cada linha com as mesmas regras das telas e mostra o que é novo, repetido ou tem erro, com o número da
  linha. A gravação confere tudo de novo e acontece em uma transação: com um erro que seja, nada entra
- **Repetido** é o paciente de mesmo nome, sem contar acentos e maiúsculas, ou a sessão do mesmo paciente no mesmo dia. O
  registro que já existe nunca é alterado. Duas sessões do paciente no mesmo dia: a segunda se registra na tela
- O valor da planilha prevalece sobre o da tabela do convênio, com aviso na prévia. O percentual de desconto vem da tabela
- Sessão com data de recebimento entra como paga. O que o mesmo pagador pagou no mesmo dia, da mesma forma, vira um só
  recebimento
- Texto que o sistema não reconhece é erro, nunca um palpite: "falta", sem dizer se cobrada ou abonada, é recusado
- Parcelas de avaliação e créditos se registram pelas telas. Não há botão para desfazer uma importação: a prévia é a hora de
  conferir
- O arquivo enviado não fica guardado no servidor
- **Exportar** baixa pacientes, sessões, cobranças e recebimentos de um ano ou de todos. As abas Pacientes e Sessões podem ser
  importadas de volta e servem de modelo

## Configuração

Tudo por variável de ambiente (ou pelo cofre de segredos da hospedagem). Nenhum valor real vai para o código nem para o
git.

| Variável | Para que serve |
| --- | --- |
| `Acesso__UsuarioInicial` e `Acesso__SenhaInicial` | Criam a conta no primeiro início. Ignoradas se já houver uma. A senha precisa ter de 15 a 128 caracteres |
| `Acesso__TentativasPorMinuto` | Limite de tentativas de login por IP e por minuto (padrão 5) |
| `Passkeys__RpId` | Domínio do site, sem `https://` nem porta (ex.: o domínio que a hospedagem der). Vazio desliga as passkeys |
| `Passkeys__Origens__0`, `Passkeys__Origens__1`... | Endereços completos de onde o site é aberto (`https://` + domínio, sem barra no fim). Precisam ser do domínio de `Passkeys__RpId` |
| `Dados__Pasta` | Onde ficam o banco e as chaves do login. Na imagem Docker, `/data` |
| `Proxy__Ativo` | `true` quando a hospedagem recebe o HTTPS e repassa HTTP para o contêiner |
| `Proxy__HeaderIp` | Header em que a hospedagem informa o IP do visitante, usado no limite de tentativas e no registro de segurança |

A hospedagem precisa de **disco persistente** em `/data` e de **HTTPS**. O passo a passo de publicação, backup e
restauração será escrito na fase 7. Atenção: trocar o domínio do site invalida as passkeys cadastradas (elas são
presas ao `Passkeys__RpId`); a senha continua funcionando para cadastrar novas.

## Senha esquecida

Não há tela nem e-mail de recuperação. Quem administra a hospedagem executa, com o sistema no ar:

```bash
docker exec NOME_DO_CONTEINER dotnet ConsultorioFinanceiro.Api.dll redefinir-senha
```

O comando mostra uma senha provisória, encerra os acessos abertos, desfaz um bloqueio por tentativas e obriga a troca
na próxima entrada. As passkeys continuam valendo. Sem Docker:
`dotnet run --project src/ConsultorioFinanceiro.Api -- redefinir-senha`.

Para conferir se o registro de segurança foi adulterado: `dotnet ConsultorioFinanceiro.Api.dll verificar-registro`
(sai com código 2 se a corrente de hashes estiver quebrada). A mesma conferência roda a cada início do sistema.

## Segurança

Segue o padrão de segurança adotado nos projetos, baseado em OWASP Top 10:2025, OWASP ASVS 5.0 nível 2,
NIST SP 800-63B-4 e LGPD. O sistema guarda dados financeiros ligados a atendimentos de saúde, então o padrão vale
inteiro. Item por item:

**1. Login**
- **Passkey (WebAuthn/FIDO2) é a entrada principal**: botão "Entrar com passkey" na tela de entrada, sem digitar o
  usuário (credencial descobrível). A verificação do usuário (digital, rosto ou PIN do aparelho) é obrigatória; o
  servidor guarda só a chave pública, o contador de assinaturas e o nome dado pela usuária. Biblioteca `Fido2`
  (fido2-net-lib), sem converter o sistema para o ASP.NET Identity.
- Cadastro e remoção de passkeys em **Conta**, só com login completo e identidade confirmada nos últimos 10 minutos.
- **Senha como alternativa**: de 15 a 128 caracteres, sem regras de composição e sem troca periódica forçada.
- Senha nova conferida contra senhas vazadas no **Have I Been Pwned** (API de faixa, k-anonymity: só os 5 primeiros
  caracteres hexadecimais do SHA-1 saem do servidor, com `Add-Padding`). Se a API não responder em 3 segundos, a senha
  é aceita e fica um aviso no log. A senha inicial não passa por essa conferência porque é provisória.
- **Hash Argon2id** (libsodium, pelo pacote NSec, que já vem com a biblioteca FIDO2), com os parâmetros da OWASP:
  19 MiB, 2 passagens, 1 linha; formato PHC. Hashes antigos (PBKDF2 do ASP.NET) são refeitos em Argon2id no próximo
  login, sem a usuária perceber. Escolhi a libsodium em vez de uma implementação em C# puro porque é a referência mais
  usada e auditada, é cerca de 10 vezes mais rápida com os mesmos parâmetros e não acrescenta dependência nova.
- Sem SMS.
- **Limite por IP** (5 tentativas por minuto) **e por conta**: 10 senhas erradas seguidas bloqueiam a senha por 15
  minutos, com aviso na tela. Usuário inexistente recebe exatamente as mesmas respostas, inclusive o bloqueio. A
  passkey continua funcionando durante o bloqueio, então quem tenta adivinhar a senha não consegue trancar a dona do
  lado de fora.

**2. Acesso mínimo**: toda rota da API exige login completo por padrão (quem for pública precisa dizer
`AllowAnonymous`); com a senha provisória, só a troca de senha funciona. A remoção de passkey confere a dona na
própria consulta ao banco (sem IDOR); os demais registros pertencem à única usuária do sistema. Os arquivos do site são
públicos e não contêm dados. Paciente, valor e cobrança nunca vão por extenso no endereço das telas, só o número do
registro, e a busca por nome vai no corpo do pedido, para o nome não aparecer em URLs nem logs.

**3. Sessão**
- Cookie `__Host-consultorio-acesso`: `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/`, sem `Domain`. O token
  antifalsificação (CSRF) usa `__Host-consultorio-csrf` e vai em toda rota que grava.
- Termina com **15 minutos sem uso** e, em qualquer caso, **12 horas depois da entrada** (o início fica gravado no
  cookie e é conferido a cada pedido; reautenticar não estende esse prazo).
- **Reautenticação** (senha ou passkey nos últimos 10 minutos) antes de ações sensíveis: trocar a senha, cadastrar ou
  remover passkey e **toda exclusão** (sessão, recebimento, avaliação, reajuste de valor desfeito e pagamento
  desaplicado de uma cobrança). As exclusões usam `Exclusao("...")`, que aplica o filtro `ExigirAutenticacaoRecente()` e
  grava o evento no registro de segurança; um teste confere que toda rota `DELETE` da API passa pelo filtro. Exportar a
  planilha do Excel usa o mesmo filtro. A tela pede a confirmação e repete a ação sozinha.
- "Sair" apaga o cookie; "**Encerrar todas as sessões**" troca o selo da conta e derruba todos os aparelhos. Trocar a
  senha também encerra os outros aparelhos.
- Em desenvolvimento (`http://localhost`) os cookies ficam sem o prefixo `__Host-`, que exige HTTPS.

**4. Transporte e segredos**: fora do desenvolvimento a API recusa HTTP e envia HSTS de um ano. Segredos só por
variável de ambiente ou cofre da hospedagem.

**5. Registro**: tabela `EventosDeSeguranca`, só-inclusão (gatilhos no banco recusam UPDATE e DELETE), com corrente
de hashes: cada evento guarda o SHA-256 do anterior mais o próprio conteúdo. Eventos: login ok e com falha (senha ou
passkey), bloqueio, reautenticação, saída, saída de todos, troca e redefinição de senha, passkey cadastrada e
removida, importações e exportações do Excel (só as quantidades e o período), e exclusões (só o tipo e o número do registro, nunca nome ou dado do paciente). Guarda data, tipo, usuária, IP e um detalhe curto; nunca senha, token, CPF ou o usuário digitado numa
tentativa errada (às vezes é a senha no campo errado). A verificação roda a cada início e pelo comando
`verificar-registro`.

**6. Código e dependências**: versões exatas de todos os pacotes; actions do GitHub travadas pelo commit. No CI:
testes, `dotnet list package --vulnerable --include-transitive` (falha com qualquer pacote vulnerável), CodeQL
(`security-extended`), gitleaks no histórico inteiro, SBOM CycloneDX da imagem Docker como artefato, e Dependabot para
NuGet, actions e imagem Docker. Consultas ao banco só pelo EF Core (parametrizadas).

**7. Configuração**: CSP estrita (`script-src 'self' 'wasm-unsafe-eval'`, sem `unsafe-inline` nem `unsafe-eval`,
`frame-ancestors 'none'`, `object-src 'none'`, `style-src 'self'`); o site não tem script nem estilo inline (nem
atributo `style`, que a CSP também bloqueia), e a ponte com o WebAuthn é o módulo `wwwroot/js/passkeys.js`. Os gráficos
do painel são SVG desenhado pelo próprio Blazor, posicionado só com atributos do SVG e classes do `app.css`, sem
biblioteca nem script de terceiros. Também `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`,
`Permissions-Policy` (passkeys só neste endereço; câmera, microfone, localização etc. desligados),
`Cross-Origin-Opener-Policy`, CORS fechado (nenhuma origem liberada), erros sem detalhe interno e `Cache-Control:
no-store` nas respostas da API.

**8/9. Dados e LGPD**: o banco guarda a conta, as passkeys, o registro de segurança e, dos pacientes, só o que o
controle financeiro precisa (nome, um contato, modalidade, valores, forma de pagamento e observações); nada de CPF nem
prontuário. Paciente não é apagado, só inativado, porque o histórico financeiro depende dele. O IP fica no registro por
segurança (interesse legítimo). As
chaves que protegem o cookie ficam sem criptografia própria em `/data`: quem lê esse disco lê também o banco, então o
acesso a ele deve ser restrito.

### Limites

O que ainda não está feito, e por quê:

- **Backup imutável** (cópia que nem quem administra a hospedagem consegue apagar ou alterar): entra com o passo a
  passo de publicação e backup, na fase 7.
- **Âncora do registro de segurança**: a corrente de hashes mostra alteração ou remoção no meio, mas não a remoção dos
  últimos eventos por quem tem acesso ao arquivo do banco. Guardar o último hash fora do servidor (junto do backup
  imutável) fecha isso na fase 7.
- **DAST antes de cada versão** (varredura do sistema no ar, como o OWASP ZAP): precisa de um ambiente publicado;
  entra na fase 7.
- **Pentest por terceiros**: antes de dados reais de pacientes entrarem em produção.
- **KMS / cofre gerenciado** para as chaves que protegem o cookie: hoje ficam no disco persistente. Depende da
  hospedagem escolhida na fase 7.
- **Teste das telas no navegador**: a cerimônia de passkey foi testada de ponta a ponta na API com um autenticador
  de software (chave P-256 gerada no teste); a ponte JavaScript (`passkeys.js`) ainda precisa de um teste manual em
  navegador real (celular e computador) antes da publicação.
- **Lock files do NuGet**: as versões já são exatas no `.csproj`; o arquivo de trava ficou de fora porque o
  WebAssembly inclui pacotes de runtime que mudam com a versão do SDK da máquina.
