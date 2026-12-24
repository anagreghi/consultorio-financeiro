# Homologação

Além dos testes automáticos, cada fase é percorrida com o sistema rodando, do ponto de vista de quem usa, só com dados
fictícios. Este arquivo registra o que foi conferido. O aceite final é da usuária.

## Fase 3: sessões, 24/12/2026

**Ambiente:** imagem Docker em modo de produção, com HTTPS, no Chromium em 375 px (celular) e 1280 px (computador). O banco
veio da fase 2, com 5 pacientes fictícios. O percurso foi conduzido por um roteiro automatizado, e as telas principais
foram conferidas por imagem.

| Conferido | Resultado |
| --- | --- |
| Banco da fase 2 abre na versão nova, com a mesma senha e os mesmos pacientes | Certo |
| Sessão comum em 3 toques a partir do início, com a data de hoje e o valor do cadastro | Certo |
| Paciente inativo não aparece no lançamento e volta quando reativado | Certo |
| CABEFI: regular R$ 49,22 e inicial R$ 98,44. Falta cobrada: R$ 0,00 e aviso de guia retida | Certo |
| Em lançamentos seguidos, a data se repete no próximo paciente | Certo |
| Hospitalar: guia simples R$ 29,70 e guia dupla R$ 59,40 | Certo |
| Atendimento social usa o valor do cadastro. Falta abonada: R$ 0,00 | Certo |
| Avaliação registra o atendimento sem valor por sessão | Certo |
| Data no futuro é recusada, com mensagem em português | Certo, depois de corrigido |
| Totais do mês: 5 atendimentos, bruto R$ 1.713,50 e líquido R$ 1.698,34 | Certo |
| Guia muda para entregue na própria lista, e o filtro de guia acompanha | Certo |
| Navegação entre meses | Certo |
| Reajuste não muda a sessão já registrada, nem quando a situação dela é corrigida | Certo |
| Sessão nova usa o valor reajustado (CABEFI inicial de R$ 120,00: líquido de R$ 110,40) | Certo |
| Excluir pede confirmação e remove só aquela sessão | Certo |
| Do cadastro chega-se às sessões do paciente, sem o nome no endereço | Certo |
| Tabela de valores mostra a guia dupla com a condição "quando autorizada" | Certo |
| Reiniciar o sistema não derruba o login nem perde dados | Certo |
| Sair encerra o acesso, e senha errada é recusada | Certo |
| Senha esquecida: o comando encerra os acessos e obriga a troca | Certo |
| Nenhum nome de paciente nos registros técnicos | Certo |
| Lista no celular e no computador, sem conteúdo cortado | Certo, depois de corrigido |

**Corrigido durante a homologação:** a mensagem de data no futuro não aparecia; na lista do computador, os nomes ficavam
espremidos em uma coluna de letras; as opções de situação tinham círculos desproporcionais; os totais quebravam linha no
celular.

**Não conferido:** aparelhos reais (iPhone e Android), Safari e Firefox, e volume grande de dados, que é da fase 7.
