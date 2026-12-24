# Consultório Financeiro

Sistema web de **controle financeiro e registro de atendimentos** para uma psicóloga autônoma, no computador e no
celular. Uso individual: uma única usuária.

**Situação:** fase 5 de 7. Já funcionam o login, o cadastro de pacientes, os valores dos convênios com reajuste por data, o
registro de sessões, com faltas e guias, os recebimentos e o painel. A importação e a exportação do Excel entram na fase 6.

## Tecnologias

C# · .NET 10 · ASP.NET Core Minimal APIs · Blazor WebAssembly · EF Core com SQLite · xUnit · Docker · GitHub Actions

## Estrutura

```
src/ConsultorioFinanceiro.Api/        API, banco e login; também entrega o site
src/ConsultorioFinanceiro.Web/        telas (Blazor WebAssembly)
src/ConsultorioFinanceiro.Contratos/  pedidos e respostas usados pelos dois lados
tests/ConsultorioFinanceiro.Tests/    testes de integração, com banco isolado e relógio fixo
```

## Rodar no computador

Requer o [.NET SDK 10](https://dotnet.microsoft.com/download). No primeiro uso, defina a conta inicial (a senha
precisa ter pelo menos 10 caracteres):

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
não são mais usadas e podem ser removidas. A documentação da API fica em `/docs`, só no ambiente de desenvolvimento.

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

## Configuração

| Variável | Para que serve |
| --- | --- |
| `Acesso__UsuarioInicial` e `Acesso__SenhaInicial` | Criam a conta no primeiro início. Ignoradas se já houver uma |
| `Dados__Pasta` | Onde ficam o banco e as chaves do login. Na imagem Docker, `/data` |
| `Proxy__Ativo` | `true` quando a hospedagem recebe o HTTPS e repassa HTTP para o contêiner |
| `Proxy__HeaderIp` | Header em que a hospedagem informa o IP do visitante, usado no limite de tentativas |

A hospedagem precisa de **disco persistente** em `/data` e de **HTTPS**. O passo a passo de publicação, backup e
restauração será escrito na fase 7.

## Senha esquecida

Não há tela nem e-mail de recuperação. Quem administra a hospedagem executa, com o sistema no ar:

```bash
docker exec NOME_DO_CONTEINER dotnet ConsultorioFinanceiro.Api.dll redefinir-senha
```

O comando mostra uma senha provisória, encerra os acessos abertos e obriga a troca na próxima entrada. Sem Docker:
`dotnet run --project src/ConsultorioFinanceiro.Api -- redefinir-senha`.

## Segurança

- Senha guardada só como hash (`PasswordHasher` do ASP.NET Core)
- Cookie de acesso `HttpOnly`, `Secure` e `SameSite=Strict`, que vence com 8 horas sem uso
- Trocar a senha encerra os acessos nos outros aparelhos
- Toda rota da API exige login por padrão, menos a entrada e `/health`. Os arquivos do site são públicos e não contêm dados
- Token antifalsificação (CSRF) em todas as rotas que gravam
- No máximo 5 tentativas de senha por minuto, por IP
- Respostas da API com `Cache-Control: no-store`
- Paciente não é apagado, só inativado. A busca por nome vai no corpo do pedido, para o nome não aparecer em URLs nem logs
- Paciente, valor e cobrança nunca vão por extenso no endereço das telas, só o número do registro
- As chaves do login ficam sem criptografia própria em `/data`: quem lê esse disco lê também o banco, então o acesso a
  ele deve ser restrito
