# Homologação

Além dos testes automáticos, cada fase é percorrida com o sistema rodando, do ponto de vista de quem usa, só com dados
fictícios. Este arquivo registra o que foi conferido. O aceite final é da usuária.

## Fase 6: Excel, 25/12/2026

**Ambiente:** imagem Docker em modo de produção, com HTTPS, no Chromium em 375 px (celular) e 1280 px (computador), sobre o
banco da fase 3 com pacientes fictícios. A planilha usada foi criada fora do sistema, com 10 pacientes e 80 sessões
inventados, títulos na linha 4 e uma linha de total. O percurso foi conduzido por um roteiro automatizado, e as telas foram
conferidas por imagem.

| Conferido | Resultado |
| --- | --- |
| Chega-se às planilhas pela tela Conta | Certo |
| Sessões antes dos pacientes: cada linha avisa que o paciente não está cadastrado, e não há como importar | Certo |
| Linha dos títulos encontrada e colunas sugeridas; 10 pacientes importados | Certo |
| Prévia de 80 sessões, sem a linha de total. Bruto de R$ 8.510,50, líquido de R$ 8.346,06 e recebido de R$ 5.309,80, iguais aos calculados fora do sistema | Certo |
| Confirmar grava as 80 sessões e junta os pagamentos em 14 recebimentos | Certo |
| A mesma planilha de novo: 80 repetidas, nada a importar | Certo |
| Aba com erros: 5 linhas apontadas pelo número, com o motivo, e importação bloqueada | Certo, depois de corrigido |
| Arquivo que não é planilha é recusado com orientação | Certo |
| Painel mostra os meses importados | Certo |
| Exportação do ano baixa o arquivo, que abre em outro programa com datas e valores corretos | Certo |
| Nenhum nome de paciente nos endereços nem nos registros técnicos | Certo |
| Percursos das fases 3, 4 e 5 repetidos sobre a versão com o novo login | Certo |

**Tempo com 15.000 sessões em um arquivo**, na máquina de desenvolvimento: prévia em 2,3 s, gravação em 6,4 s e exportação em
2,1 s. O sistema chegou a usar cerca de 475 MB de memória, o que conta na escolha da hospedagem, na fase 7.

**Corrigido durante a homologação:** mensagens de erro de valor e de tipo de atendimento, que não diziam bem o que fazer; um
título que quebrava linha no celular.

**Não conferido:** aparelhos reais, Safari, Firefox e o próprio Microsoft Excel. As planilhas foram lidas e abertas com o
openpyxl.

## Fase 5: painel, 24/12/2026

**Ambiente:** imagem Docker em modo de produção, com HTTPS, no Chromium em 375 px e 1280 px. O banco veio da fase 3, só com
dados fictícios. Os percursos das fases 3 e 4 foram repetidos na versão nova.

| Conferido | Resultado |
| --- | --- |
| O painel abre logo após entrar, no mês atual: bruto de R$ 1.713,50, líquido de R$ 1.698,34 e 5 atendimentos | Certo |
| Pagamento registrado aparece em recebido e sai do pendente | Certo |
| Sessão de dois meses atrás conta na produção daquele mês e entra no atraso | Certo |
| Avaliação entra por parcela: a entrada no mês atual e as próximas na previsão | Certo |
| Tocar em uma coluna do gráfico mostra o mês e os dois valores | Certo |
| No ano, o total, a soma das modalidades e a soma da tabela mensal são iguais | Certo |
| Filtro de modalidade recalcula indicadores e valores a receber | Certo |
| Ano sem registros aparece zerado | Certo |
| Com 5 anos e 15.000 sessões, os totais são iguais aos calculados fora do sistema | Certo |

**Tempo com 5 anos e 3.000 sessões por ano** (na máquina de desenvolvimento, com servidor e navegador juntos):

| O quê | Tempo |
| --- | --- |
| Calcular o painel, no servidor | cerca de 0,1 s |
| Trocar de mês para ano, até a tela mudar | menos de 0,1 s |
| Recarregar a página inteira até o painel aparecer | 1,2 s |
| Abrir a lista de sessões ou a de cobranças | menos de 0,3 s |

Na hospedagem, some o tempo da internet e a diferença de máquina. A medição será repetida na fase 7.

**Corrigido durante a homologação:** as barras dos gráficos tinham contornos indevidos, e no celular os nomes dos meses se
encostavam.

**Não conferido:** aparelhos reais, Safari e Firefox.

## Fase 4: recebimentos, 24/12/2026

**Ambiente:** o mesmo da fase 3: imagem Docker em modo de produção, com HTTPS, no Chromium em 375 px e 1280 px. O banco
veio da fase 3, com 5 pacientes e 6 sessões fictícias. O percurso da fase 3 foi repetido na versão nova, sem diferenças.

| Conferido | Resultado |
| --- | --- |
| Sessões já registradas aparecem como cobranças: R$ 1.698,34 a receber, nada em atraso | Certo |
| Pagamento integral em 2 toques a partir da lista, com valor e data preenchidos | Certo |
| Pagamento parcial: de R$ 40,00 entram R$ 15,00, e R$ 25,00 continuam a receber | Certo |
| Sessão de mês anterior vencida aparece em atraso, com total separado | Certo |
| Depósito do CABEFI de R$ 150,00 para R$ 196,88: quita duas sessões, e R$ 46,88 ficam pendentes | Certo |
| Aplicar mais do que o valor recebido é barrado antes de salvar | Certo |
| Pagamento antecipado de R$ 100,00 vira crédito; R$ 25,00 quitam uma cobrança e R$ 75,00 sobram | Certo |
| Avaliação de R$ 2.000,00 com entrada de R$ 500,00 e 3 parcelas, uma em atraso | Certo |
| Entrada recebida: saldo restante de R$ 1.500,00 | Certo |
| Renegociar em 5 parcelas mantém a entrada paga; soma diferente do contratado não salva | Certo |
| Sessão paga não pode ser corrigida; o aviso leva até o pagamento, que se desfaz com confirmação | Certo |
| Excluir o depósito do CABEFI reabre as três sessões | Certo |
| Mudar o vencimento de uma cobrança tira o atraso | Certo |
| Dia de vencimento do CABEFI vale para a próxima sessão e não muda as anteriores | Certo |
| Recebidos do mês somam R$ 2.115,50, com crédito de R$ 1.575,50; o mês anterior está vazio | Certo |
| Do cadastro chega-se às cobranças do paciente | Certo |
| Cadastro novo de avaliação segue direto para entrada e parcelas | Certo |
| Reiniciar o sistema mantém o login, as cobranças e os recebimentos | Certo |
| Nenhum nome de paciente nos endereços nem nos registros técnicos | Certo |

**Corrigido durante a homologação:** o botão "Receber" da lista estava sem o estilo de botão; no celular, um filtro aparecia
cortado, valores quebravam linha e as parcelas da avaliação ocupavam uma tela muito comprida.

**Não conferido:** aparelhos reais, Safari e Firefox, e volume grande de dados, que é da fase 7.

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
