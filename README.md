# TruckYard

[![Integração contínua](https://github.com/DerickDutraDev/Gerenciamento-Caminh-o-CDRS/actions/workflows/truckyard.yml/badge.svg?branch=main)](https://github.com/DerickDutraDev/Gerenciamento-Caminh-o-CDRS/actions/workflows/truckyard.yml)

Aplicação de portaria para registrar entradas e saídas pela placa, consultar o pátio e acompanhar cargas e documentos de cada veículo. A interface usa React 19 com TypeScript, a API usa ASP.NET Core 10 e o banco é SQLite.

![Pátio com veículos em carga, em descarga e com viagem planejada](docs/patio.png)

## Executar com Docker

Com Docker e Compose disponíveis, execute na raiz do repositório:

```sh
git clone https://github.com/DerickDutraDev/Gerenciamento-Caminh-o-CDRS.git
cd Gerenciamento-Caminh-o-CDRS
docker compose up --build -d
```

Abra o [TruckYard](http://localhost:8080). O Compose escuta na interface local e usa a porta definida em `TRUCKYARD_PORT` ou 8080. A aplicação executa as migrações na inicialização. Os volumes `dados` e `notas` armazenam o SQLite, as chaves de sessão e os anexos. O volume `snapshots` guarda as cópias locais. Use `docker compose ps` para conferir a saúde do serviço.

O Docker compila o frontend com Node.js 24 e Vite. A imagem final contém o runtime do ASP.NET e os arquivos compilados. Para executar com Compose, basta ter o Docker instalado.

### Primeiro acesso

Na primeira execução, inclusive ao atualizar uma instalação sem usuários, execute na pasta do projeto:

```sh
docker compose exec web cat /app/data/first-access.txt
```

Cole o código na tela de primeiro acesso e escolha o usuário e a senha do administrador. A senha exige pelo menos 12 caracteres, com maiúsculas, minúsculas e números. Se o contêiner reiniciar antes do cadastro, consulte o novo código. Após a criação da conta, o código é removido.

### Perfis de acesso

| Perfil | Permissões |
| --- | --- |
| Gestor | Consulta a frota, os motoristas, as manutenções, as viagens, as cargas, os documentos, os custos, o financeiro, as análises e os relatórios. |
| Operador | Também gerencia caminhões, motoristas, quilometragem e serviços, registra movimentações, planeja viagens e inclui cargas, notas, despesas, fretes e recebimentos. |
| Administrador | Também define a capacidade dos caminhões, remove veículos sem histórico, acessa o [Swagger](http://localhost:8080/swagger), configura a unidade, gerencia os usuários, estorna despesas e consulta a auditoria. |

Em **Administração**, crie contas, altere perfis, desative acessos ou inicie uma recuperação de senha. Alterar o acesso encerra as sessões da conta.

### Senha e sessões

Abra **Senha e sessões** para conferir o navegador, o sistema informado pelo dispositivo e as horas de entrada e expiração. A identificação do aparelho é aproximada. Encerre outra sessão pelo botão ao lado dela ou use **Sair** para encerrar a atual. A troca de senha exige a senha vigente e mantém apenas a sessão que realizou a alteração.

**Se alguém esquecer a senha**

1. Após confirmar a identidade da pessoa, um administrador abre **Administração → Contas e permissões → Recuperar acesso** e confirma a própria senha.
2. O administrador entrega o código em canal privado. A emissão encerra as sessões da conta e substitui o código anterior. A senha anterior continua válida até a troca. Em caso de suspeita de uso indevido, desative o acesso.
3. Em **Esqueci minha senha**, a pessoa informa usuário, código e nova senha. O código é de uso único e vale por 15 minutos. A recuperação bem-sucedida encerra as sessões, libera o bloqueio por tentativas e exige novo login.

Se o único administrador perder o acesso, quem administra o servidor pode emitir um código para uma conta administrativa ativa. Substitua `admin` pelo nome da conta. O comando altera o estado de segurança da conta. Trate a saída como uma senha e não a cole em chamados ou logs.

```powershell
docker compose exec -T web dotnet TruckYard.dll recovery admin
```

A aplicação registra a emissão e a recuperação na auditoria, sem gravar o código ou a senha nos eventos. A recuperação não exige um servidor de e-mail.

**Integrações** · O fluxo que permitia ao administrador definir a senha de outra conta em `POST /api/admin/users/{id}/password` foi substituído por `POST /api/admin/users/{id}/recovery` com `currentPassword` do administrador e `POST /api/session/recover` com `username`, `code` e `newPassword` na sessão anônima. O upload de NF-e deixou de expor `filePath`. Use o identificador do documento em `GET /api/nfe/download/{id}`.

A API usa cookies de sessão. Consulte `GET /api/session` e envie o campo `token` no cabeçalho `X-CSRF-TOKEN` das operações de escrita, mantendo os cookies. Depois de entrar com `POST /api/session/login` (campos `username` e `password`), consulte a sessão de novo para obter o token autenticado. O painel e o Swagger fazem isso automaticamente.

### Limites e disponibilidade

A [política de requisições](TruckYard/Security/RequestLimits.cs) usa janelas de um minuto por processo. Login, recuperação e primeiro acesso compartilham 12 pedidos por IP. Troca de senha e emissão de código compartilham cinco pedidos por conta. Nas outras rotas da API, cada conta tem 300 leituras e 90 gravações por minuto. Para chamadas anônimas, vale o IP da conexão. Ao exceder um limite, a API responde com HTTP 429, código `rate_limited` e o tempo de espera em segundos no cabeçalho `Retry-After`. Cinco falhas de login bloqueiam a conta por 15 minutos, inclusive quando as tentativas vêm de navegadores diferentes. Revise os limites e a identificação do IP antes de usar um proxy compartilhado.

O Docker consulta [`/health`](http://localhost:8080/health) a cada 30 segundos e marca o contêiner como `unhealthy` após três falhas consecutivas fora do período de inicialização. A sonda consulta a configuração da unidade no banco. Ela responde com HTTP 200 ou 503 sem expor caminhos, registros ou detalhes da exceção. Acompanhe os erros com `docker compose logs web`. A sonda não testa anexos nem envia alertas externos.

Em **Administração → Saúde do sistema**, confira a conexão com o banco e a última verificação do backup diário. O botão atualiza a consulta ao banco e lê a situação da cópia. A verificação automática ocorre na inicialização e na primeira cópia diária do processo. Se falhar, o serviço tenta de novo a cada 15 minutos. A saúde pública não expõe esses detalhes.

Os logs do contêiner usam JSON. A API registra falhas e requisições a partir de 500 ms com método, modelo da rota, status, duração e identificador de rastreamento. O cabeçalho `X-Trace-Id` corresponde ao `traceId` dos erros. Para localizar um evento, substitua o identificador no comando.

```powershell
docker compose logs --no-log-prefix web | Select-String -SimpleMatch "IDENTIFICADOR"
```

### Backup e restauração

Com o Compose, o [serviço de backup](TruckYard/Services/DailyBackup.cs) verifica na inicialização e a cada 15 minutos se já existe uma cópia do dia em UTC. Após o primeiro cadastro, mantém as sete cópias diárias mais recentes. As cópias manuais são preservadas. O [processo](TruckYard/Services/BackupStore.cs) usa a API de backup do SQLite com a aplicação em funcionamento, copia os anexos referenciados pelo banco e registra hashes SHA-256. Apenas cópias concluídas são publicadas. A recuperação exige novo login porque as chaves de sessão ficam fora da cópia.

O volume local também pode ser perdido com o disco ou com `docker compose down -v`. Guarde uma cópia em armazenamento externo com acesso restrito. O backup contém contas, histórico e documentos e não é criptografado pela aplicação. Os hashes permitem identificar danos acidentais. Use uma origem confiável para restaurar.

Para criar uma cópia manual e exportá-la para fora do repositório, execute no PowerShell a partir da raiz.

```powershell
$origem = docker compose exec -T web dotnet TruckYard.dll backup
if ($LASTEXITCODE -ne 0) { throw "Falha no backup" }
$destino = Join-Path $HOME ("TruckYard-" + (Split-Path $origem -Leaf))
docker compose cp "web:$origem" $destino
```

Para conferir uma cópia sem restaurar os dados, execute o comando abaixo com o caminho interno obtido em `$origem`. Ele verifica o manifesto, a integridade do SQLite, as chaves estrangeiras e os anexos referenciados. Nos downloads, a aplicação também confere o conteúdo quando há hash registrado. Anexos legados sem hash não permitem essa comparação.

```powershell
docker compose exec -T web dotnet TruckYard.dll verify $origem
```

Para testar a recuperação, use a pasta exportada em `$destino`. Os comandos criam outro projeto com volumes vazios e porta local aleatória. Se os volumes de dados ou anexos já estiverem em uso, a restauração é recusada.

```powershell
$projeto = "truckyard-recuperacao-" + [guid]::NewGuid().ToString("N")
docker compose -p $projeto run --rm --build --no-deps -v "${destino}:/copia:ro" web restore /copia
if ($LASTEXITCODE -ne 0) { throw "Falha na restauração" }
$portaAnterior = $env:TRUCKYARD_PORT
try {
    $env:TRUCKYARD_PORT = "0"
    docker compose -p $projeto up -d --wait
    docker compose -p $projeto port web 8080
} finally {
    $env:TRUCKYARD_PORT = $portaAnterior
}
```

Entre pelo endereço exibido, confira uma viagem e baixe um anexo. Para parar a instância recuperada preservando os volumes, use `docker compose -p $projeto down`.

### Desenvolvimento do frontend

Com a aplicação do Compose em execução na porta 8080, use Node.js 24 e npm em outro terminal.

```sh
cd frontend
npm ci
npm run dev
```

Abra o endereço exibido pelo Vite, normalmente [localhost:5173](http://localhost:5173). O servidor encaminha as chamadas de `/api` e a conexão SignalR de `/live` para `http://127.0.0.1:8080`. As duas interfaces usam a mesma base de dados. Para aplicar as alterações à versão servida na porta 8080, execute `docker compose up --build -d` na raiz.

Para executar diretamente com o SDK .NET 10, rode `npm ci` e `npm run build` em `frontend` antes de iniciar `dotnet run --project TruckYard` na raiz. Os arquivos gerados em `TruckYard/Pages/ui` ficam fora do Git.

## Demonstração

As imagens do pátio, do painel e dos relatórios usam dados simulados. Na primeira visita, a interface segue o tema do sistema. Use **Tema escuro** para mudar a preferência neste navegador. No celular, abra o menu pelo botão ao lado do logotipo. A tecla Esc fecha o menu e devolve o foco ao botão.

1. Em **Motoristas**, cadastre um motorista de demonstração com a validade da CNH no futuro. No **Pátio**, abra **Novo caminhão**, informe a placa DEMO-01, o modelo e o motorista. Como administrador, defina 1.000 kg de capacidade útil para o exemplo. Mantenha a situação inicial **Fora do pátio**.
2. Em **Frota**, clique em **Entrada** ao lado da placa e confirme. Em **Pátio**, clique na placa e escolha **Carregar**.
3. Clique em **Planejar viagem** e informe Campinas como origem e Santos como destino. Abra a placa novamente para **Adicionar carga**. Informe 20 kg e use Guarujá como destino dessa carga. Em **Cargas e documentos**, selecione a carga e envie o XML de uma NF-e ou outro anexo.
4. No **Pátio**, clique em **Iniciar viagem** e confira motorista e destino. Ao confirmar a saída, o caminhão deixa o pátio e aparece em **Em trânsito**.
5. Quando o veículo voltar, use **Retorno** e confirme. No **Painel**, busque a placa e selecione a viagem concluída e escolha **Registrar entrega**. Para uma entrega parcial, informe 15 kg e o motivo. O painel registra 5 kg de retorno.

![Painel com a distribuição da frota, últimas movimentações e consulta de viagens por placa](docs/historico.png)

## Central de pendências

Acesse **Pendências** para consultar a unidade. Os quatro filtros mostram as contagens da operação inteira. O primeiro item da lista é o retorno mais atrasado, quando houver. Selecione a placa para consultar o histórico do caminhão, do evento mais recente ao mais antigo.

| Filtro | Quando o item aparece | Ação disponível ao operador |
| --- | --- | --- |
| Retornos em atraso | A saída ocorreu, o retorno previsto passou e a viagem continua aberta | Conferir a viagem e justificar o atraso no retorno |
| CNHs irregulares | A validade está ausente ou terminou antes de hoje no horário de São Paulo, inclusive para motoristas sem veículo | Atualizar o cadastro |
| Manutenção | Há manutenção em andamento ou a quilometragem atingiu a revisão prevista | Consultar o histórico de manutenção |
| Entregas pendentes | A viagem saiu e a carga continua sem resultado, mesmo após o retorno | Registrar o resultado da carga selecionada |

![Central com quatro pendências simuladas e os atalhos para registrar retorno, entrega, CNH e manutenção](docs/pendencias.png)

[Ver a central no celular](docs/pendencias-celular.png)

Use **Ctrl + K** ou **⌘ + K** em qualquer tela autenticada para abrir a busca rápida. No celular, toque na lupa do menu superior. A janela mostra até cinco resultados. Use **Tab** para escolher um deles, **Enter** no campo para ver a lista completa ou **Esc** para voltar ao campo anterior. Com um formulário modal aberto, o atalho fica suspenso.

A **busca global** encontra placa com ou sem hífen, modelo, motorista, origem, destino, número da viagem, arquivo, destinatário ou chave da NF-e. Use `#123` para localizar uma viagem pelo número. Os links de documentos e entregas preservam a viagem de origem. Gestores acessam as consultas em modo de leitura.

A [consulta da central](TruckYard/Data/OperationsQuery.cs) usa os registros operacionais existentes. O SQLite calcula contagens e páginas de 20 itens na mesma transação de leitura. A linha do tempo inclui eventos com data registrada, como início do carregamento, saída, entrada, cancelamento, documentos, resultados de entrega e manutenção. A auditoria administrativa permanece separada.

## Regras de negócio

| Situação na portaria | Resultado esperado |
| --- | --- |
| Cadastrar um caminhão | O modelo precisa ter de 1 a 100 caracteres após remover espaços nas pontas. A situação inicial pode ser fora do pátio, no pátio, carregando ou descarregando. Trânsito e manutenção exigem operações próprias. |
| Cadastrar `abc-1234` e depois `ABC 1234` | A segunda tentativa é recusada. O cadastro e a busca por placa ignoram espaços, hífens e diferenças entre maiúsculas e minúsculas. |
| Dois operadores planejam destinos diferentes para a mesma placa | Apenas uma viagem fica aberta. A outra tentativa recebe HTTP 409, inclusive se a primeira viagem ainda aguarda a saída. |
| Dois caminhões do mesmo modelo, com placas diferentes | Podem viajar ao mesmo tempo, na mesma rota ou em rotas diferentes, cada um com seu motorista e seus documentos. |
| A carga começa antes da partida | O caminhão continua no pátio. A saída encerra o carregamento, registra a partida e retira o veículo da lista do pátio. |
| Anexar várias NF-e à mesma viagem | O sistema aceita documentos diferentes, mesmo com nomes iguais. Bloqueia conteúdo repetido ou uma chave fiscal já registrada. |
| Uma rota foi cancelada e outra foi planejada enquanto a tela estava aberta | A operação que ainda aponta para a viagem anterior é recusada. O operador precisa conferir o destino atual. |
| Alterar a placa durante uma viagem | A troca de placa fica bloqueada desde o planejamento até o cancelamento ou retorno. O identificador interno preserva o histórico após uma correção de placa. |
| Registrar carga ou nota sem viagem aberta | O registro fica em **Sem viagem vinculada** e permanece avulso quando uma nova viagem é planejada. Cargas exigem descrição e peso positivo. Veículos com cargas ou notas não podem ser excluídos. |

Uma viagem está aberta enquanto não foi concluída nem cancelada. Somente o retorno da viagem que partiu a conclui. O cancelamento exige justificativa e só é permitido antes da saída. Uma movimentação de portaria também pode ocorrer sem roteiro planejado.

### Capacidade e reenvios

O administrador informa a **capacidade útil** em **Frota → Editar cadastro**. Caminhões antigos continuam sem capacidade definida até o preenchimento. Informe o valor real para liberar novas cargas. O sistema aceita de 0,01 a 1.000.000 kg com até duas casas decimais. O teto é técnico. O limite de cada caminhão vem do cadastro.

- A carga exige caminhão no pátio e fora de manutenção. A API soma os pesos da viagem e das cargas avulsas em aberto, inclusive quando a rota é planejada depois do carregamento. A conferência ocorre no lançamento, na redução da capacidade e na saída.
- O retorno libera a capacidade e preserva o histórico. Avulsas anteriores à atualização permanecem na conta até a próxima entrada.
- Para outro volume de mesma descrição e peso, informe um **lote** distinto. O sistema recusa repetições sem lote e também o uso de um lote já associado a uma carga ativa do veículo.
- A verificação ocorre na transação de escrita do SQLite. Os identificadores das operações persistem entre sessões e contas. Repetir uma operação concluída devolve o registro anterior. Reutilizar a identificação com dados diferentes gera conflito.

### Planejar uma viagem pelo XML

Em **Pátio → Importar NF-e**, selecione até dez XMLs da mesma viagem, somando até 10 MiB. A prévia não grava dados. Confira o caminhão, a rota e uma carga por nota. Complete os campos em branco e confirme. Se o caminhão tiver uma viagem planejada, a tela mostra seu número e mantém a rota. A importação não registra a saída.

| Informação | Como o sistema usa o XML |
| --- | --- |
| Origem e destino | Prioriza município e UF de retirada e entrega. Na ausência desses grupos, sugere os endereços fiscais do emitente e do destinatário. O operador pode ajustar a rota nova e os destinos individuais. |
| Placa | Compara a placa com a frota no pátio, ignorando hífen e espaços. Sem placa, o operador escolhe o veículo. Placas divergentes exigem lotes separados. |
| Mercadoria | Reúne os nomes distintos de produtos em uma descrição editável. Se o texto ultrapassar 200 caracteres, o operador resume a carga. |
| Peso e volumes | Soma os grupos de transporte de cada nota. Exibe peso líquido e quantidade de volumes quando completos. A capacidade considera o bruto de cada carga, arredondado para cima a 0,01 kg. |
| Peso incompleto | O operador informa o bruto total. A API exige pelo menos a soma dos pesos conhecidos, usando o líquido de um volume apenas como limite inferior na falta do bruto. |
| Entregas | Uma nota gera uma carga vinculada ao XML. Se os destinos divergirem, confira o destino final e mantenha uma entrega por carga. Para anexar várias notas a uma única carga já cadastrada, use o Painel. |

A prévia sinaliza transportadoras e origens distintas. Os dados fiscais não determinam o preço do frete, o motorista nem o horário de retorno. O operador confere esses dados nos fluxos próprios.

**Decisão técnica** · O navegador envia os arquivos a `POST /api/nfe/preview` e os reenvia com a confirmação a `POST /api/nfe/import`. O servidor relê os arquivos, compara os hashes e as versões, verifica a chave fiscal e aplica as mesmas regras do cadastro manual. A viagem, as cargas e os vínculos são gravados na mesma transação. Se uma nota falhar, a aplicação desfaz o lote e remove os arquivos criados na tentativa. Um reenvio idêntico com o mesmo identificador devolve o resultado anterior. A migração `ImportInvoiceLoads` adiciona campos opcionais e preserva os anexos antigos.

### Simular rota e consolidar cargas

Em **Pátio → Importar NF-e**, complete a origem, o destino final, as entregas e os pesos. Abra **Simular rota e custos**. Deixe o caminhão em branco para receber uma sugestão quando as notas não tiverem placa. Se já houver uma viagem planejada, abra a placa no pátio e escolha **Simular rota e custos** para analisar as cargas registradas antes da saída.

- **Caminhão e ocupação.** A simulação soma a carga atual, inclusive avulsas, e o lote novo. Respeita a placa, a capacidade e a disponibilidade no pátio. Para recomendar um veículo, exige motorista com CNH válida, exclui descarga e manutenção e verifica a próxima revisão quando há quilometragem. Prioriza uma viagem planejada compatível, depois leituras de revisão completas, revisão distante e menor sobra em kg. O operador confirma a escolha.
- **Consolidação.** Cada parada mostra o peso e as notas novas daquele município. A estimativa de saídas evitáveis compara o lote com o cenário de uma saída por nota a partir da mesma origem. Três notas em uma viagem nova podem evitar duas saídas. Se couberem em uma viagem já planejada, podem evitar três. O cálculo depende de compatibilidade de coleta, carga e horários, que o operador deve verificar.
- **Sequência sugerida.** A partir da origem, o sistema escolhe o próximo município mais próximo e deixa o destino final para o fim se houver entrega nele. Cada grupo começa em uma parada e inclui as paradas seguintes que ficam até 30 km dela. As distâncias em linha reta entre pontos municipais usam a fórmula de Haversine. O operador deve conferir as estradas, restrições de trânsito e janelas de entrega. Cidades ambíguas exigem a UF, por exemplo `Santa Maria/RS`. Se faltar uma localização ou houver mais de 100 municípios de entrega, a tela lista as cargas sem calcular distâncias.
- **Custo e resultado.** Informe o percurso rodoviário total previsto e o custo médio por km, ou deixe ambos vazios para consultar o histórico. O frete total informado permite estimar resultado e margem. Com 200 km a R$ 2,75/km e frete de R$ 500, o custo estimado é de R$ 550 e o resultado é negativo em R$ 50, com margem de −10%. O cálculo financeiro nunca usa quilômetros em linha reta nem o valor dos produtos.

**Decisões técnicas**

O endpoint `POST /api/insights/plan` consulta a frota e as despesas no mesmo instante de leitura do SQLite. É uma simulação para operadores e administradores. Nenhum lançamento é gravado e nenhuma capacidade fica reservada. A importação continua relendo o XML e verificando as regras no servidor. Para reavaliar a operação após mudar um campo, simule novamente.

A estimativa histórica considera as 100 viagens mais recentes da mesma origem e destino final, concluídas nos últimos 365 dias. Compara o conjunto de municípios atendidos e calcula a mediana de despesas ativas de até dez viagens com custo positivo. São necessárias ao menos três amostras. A comparação dos extremos usa a mesma regra da busca histórica, ignorando caixa e espaços nas pontas. Fretes e despesas simulados não alteram os indicadores reais.

As coordenadas ficam [no projeto](TruckYard/Data/Geography/Municipalities.csv), com 5.571 registros adaptados da base [Municípios Brasileiros](https://github.com/kelvins/municipios-brasileiros/tree/503e2f70bbf1b4b7ec0b1f68b09086ccc38fe861) de Kelvin S. do Prado, sob [licença MIT](TruckYard/Data/Geography/LICENSE.txt). O cálculo funciona offline e não envia os destinos a serviços externos.

### NF-e e comprovantes

No **Painel**, selecione placa, viagem e, opcionalmente, uma carga. Cada carga aceita vários documentos. O servidor confere se a carga pertence ao caminhão e à viagem. O limite por arquivo é 10 MiB.

O leitor aceita XML `NFe` ou `nfeProc` de NF-e modelo 55 com chave numérica. Ele extrai a chave e o nome do destinatário quando disponível. Confere o dígito verificador, o modelo, a série, o número e a chave do protocolo quando presente, conforme o [Manual de Orientação do Contribuinte](https://moc.sped.fazenda.pr.gov.br/NFe_NFCe/VisaoGeral.html) e o [leiaute da NF-e](https://moc.sped.fazenda.pr.gov.br/NFe_NFCe/Leiaute.html). A leitura local não valida assinatura digital, esquema fiscal completo ou autorização da Sefaz.

PDFs e imagens aceitam chave manual opcional. O índice único da chave vale para toda a instalação. O servidor também compara o SHA-256 dos arquivos, inclusive os antigos que ainda estejam em disco. Arquivos diferentes sem chave podem representar a mesma nota. Não há OCR nem extração retroativa de chaves.

### Entregas por destino

Cada carga pode ter um destino próprio. Sem preenchimento, a tela mostra o destino principal da viagem. Depois da saída, o operador pode registrar o resultado no painel, inclusive após o retorno.

| Resultado | Peso entregue | Retorno |
| --- | --- | --- |
| Completa | Peso integral | Zero |
| Parcial | Maior que zero e menor que o peso da carga | Saldo |
| Recusa ou devolução | Zero | Peso integral |

Resultados diferentes de entrega completa exigem motivo. Cada carga tem um resultado definitivo. Repetir o mesmo resultado preserva o lançamento. Tentar sobrescrevê-lo gera conflito. O saldo de retorno usa os dados informados pelo operador.

### Integração com a API

**Atualização do contrato.** Clientes anteriores precisam atualizar as chamadas de gravação. Consulte a frota em `GET /api/trucks/page` ou `GET /api/trucks/overview`, os motoristas em `GET /api/drivers` e as viagens em `GET /api/trucks/{id}/trips`. Guarde os dados exibidos na abertura do formulário e use essa mesma versão ao salvar.

| Gravação | Dados de confirmação obrigatórios |
| --- | --- |
| Editar caminhão, vínculo ou situação | `expectedVersion` do caminhão, `expectedStatus`, `expectedDriverId` e `expectedTripId`. Use zero para motorista ou viagem ausentes. Vincule pelo `driverId` do cadastro e use zero para desvincular. O campo `driverName` não cria motoristas. |
| Registrar entrada ou saída | Os mesmos quatro campos da edição, mais `truckId` e `operationId`. |
| Planejar viagem | `expectedVersion` do caminhão e `operationId`. Origem e destino exigem de 1 a 120 caracteres cada. |
| Alterar previsão ou cancelar viagem | `expectedVersion` da viagem. |
| Editar motorista | `expectedVersion` do motorista. |
| Alterar quilometragem, abrir ou concluir manutenção | `expectedVersion` do caminhão. Durante a manutenção, informe a leitura na conclusão. |
| Excluir caminhão | `expectedVersion` do caminhão como parâmetro de consulta da URL. |

Gere um `operationId` por ação de planejamento ou portaria. Se faltar a resposta, reenvie a mesma operação com os mesmos dados, inclusive a versão original. Diante de HTTP 409, apresente o conflito e recarregue o registro para nova conferência. Substituir a versão automaticamente pode aplicar a intenção antiga a um veículo que já mudou.

A migração `VersionDriverRecords` cria versões para os motoristas e inicializa versões vazias de caminhões e viagens antigas. Versões já preenchidas são preservadas.

| Rota | Campos |
| --- | --- |
| `POST /api/cargo` | JSON com `truckId`, `expectedTripId`, `operationId`, `description`, `weightKg` e os campos opcionais `lot` e `destination`. |
| `POST /api/nfe/upload/{truckId}` | `expectedTripId` e `operationId` na URL. Envie `file` e, se necessário, `cargoId` e `accessKey` como multipart. |
| `PUT /api/cargo/{id}/delivery` | JSON com `truckId`, `tripId`, `outcome` (`Delivered`, `Partial`, `Refused` ou `Returned`), `deliveredKg` e `reason`. |

**Mudança para clientes da API.** Nos dois POSTs, gere um UUID para cada novo lançamento e reutilize o mesmo `operationId` nas tentativas após falha de conexão. Informe em `expectedTripId` a viagem vista pelo operador ou zero para um registro avulso. O servidor responde com HTTP 400 se faltar um identificador e 409 se a viagem mudou antes de um novo lançamento.

## Custos de viagem

Abra **Custos** e selecione uma placa ou use **Custos e quilometragem** na viagem do painel. A consulta começa nos últimos 30 dias e aceita períodos de até 366 dias. A data da saída determina o período, mesmo quando o comprovante chega depois do retorno. As abas **Viagens**, **Veículos** e **Rotas** exportam o período completo em CSV. O filtro de texto afeta apenas a lista na tela.

![Distribuição de custos e viagens do período com dados simulados](docs/custos.png)

### Lançamentos e quilometragem

- Após a saída, o operador ou administrador pode informar abastecimento, pedágio e manutenção atribuídos à viagem. O valor é o total pago em reais, de R$ 0,01 a R$ 1.000.000,00. Apenas o abastecimento exige litros, de 0,001 a 10.000, com até três casas decimais. Ordens de manutenção não geram cobranças automáticas.
- Informe o emissor e o número do comprovante. A identificação é única entre as despesas ativas da unidade. A aplicação desconsidera diferenças de caixa e espaços redundantes. Reenviar a mesma operação devolve o lançamento original. Reutilizar o identificador com outros dados ou cadastrar novamente o comprovante gera conflito, inclusive entre contas.
- Após o retorno, registre os valores do hodômetro na saída e na chegada. O segundo deve ser maior. A leitura conhecida antes da saída serve como limite inferior. Lançamentos históricos respeitam as demais viagens medidas e as manutenções, sem reduzir a leitura atual do caminhão. O aumento da leitura atualiza a situação da revisão preventiva.
- Confira os dados antes de salvar. As leituras são definitivas. Para corrigir uma despesa, o administrador deve estorná-la com justificativa. O valor e os litros saem dos cálculos, mas o registro permanece no histórico. O comprovante pode ser usado em um novo lançamento. Reenviar a operação original após o estorno gera conflito.

### Indicadores de eficiência

O total inclui todas as despesas das viagens do período, inclusive em trânsito. Os índices consideram viagens concluídas com despesas e dividem os totais das viagens elegíveis, sem calcular uma média das médias. Cada cartão mostra quantas viagens entraram na conta. Um traço indica que faltam dados.

| Indicador | Cálculo |
| --- | --- |
| Custo por km | Despesas das viagens com distância registrada divididas pelos quilômetros dessas viagens. |
| Consumo estimado | Quilômetros das viagens com leituras e abastecimento divididos pelos litros comprados nelas. Variações no nível do tanque afetam a estimativa. |
| Custo por entrega | Despesas das viagens sem cargas pendentes divididas pela quantidade de cargas entregues integral ou parcialmente. Recusas e devoluções mantêm o custo sem acrescentar entregas. |

O relatório agrupa veículos pelo identificador do cadastro e exibe a placa da saída mais recente do grupo, quando registrada. A rota mantém a direção entre origem e destino. Zeros no total representam a ausência de despesas lançadas. [Exemplo de uma viagem no celular](docs/custos-celular.png).

As consultas usam `GET /api/costs?from=...&until=...` com início inclusivo e fim exclusivo e `GET /api/costs/{tripId}`. Para gravar, use `POST /api/costs/{tripId}/expenses` com `truckId`, `operationId` (UUID mantido em reenvios), `category` (`Fuel`, `Toll` ou `Maintenance`), `receipt`, `amount` e `liters` apenas para combustível. O registro de distância usa `PUT /api/costs/{tripId}/distance` com `truckId`, `startKm` e `endKm`.

## Financeiro

Em **Financeiro → Sem frete**, abra a viagem pela placa. Após a saída, o operador ou administrador pode registrar um frete por viagem, com cliente, valor e vencimento a partir do dia da saída. A mesma tela mostra despesas, recebimentos e saldo. O gestor tem acesso de leitura.

![Resultado mensal de viagens com dados simulados](docs/financeiro.png)

- **Recebimentos** podem ser parciais. Cada pagamento exige uma referência única na unidade. O valor deve ficar entre R$ 0,01 e o saldo, com até duas casas decimais. O frete admite até R$ 1.000.000,00. Confira antes de confirmar. O registro é manual, sem integração bancária, edição do frete ou estorno de recebimentos.
- **Contas a receber** reúne saldos positivos de todos os anos por ordem de vencimento, inclusive em trânsito. Uma conta vence ao final do dia indicado, pelo horário de Brasília. Após a quitação ela sai da lista e os recebimentos continuam disponíveis na viagem.
- **Resultado** é o frete menos as despesas ativas da viagem. A receita, as despesas e a margem do painel consideram somente viagens concluídas com frete informado. Despesas ainda não lançadas podem superestimar a margem. A aba **Com prejuízo** lista os resultados negativos.
- **Mensal**, **Veículos** e **Rotas** usam o ano de saída pelo horário de Brasília. A margem de cada grupo é o resultado total dividido pela receita total, em percentual. Sem receita, a margem fica em branco (—). Os valores recebidos e em aberto incluem viagens em trânsito e seguem o mês de saída da viagem, independentemente da data do pagamento.
- O CSV exporta as viagens do ano, do filtro **Com prejuízo** ou **Sem frete**, ou todas as contas em aberto na tela de recebíveis. A busca de texto e a paginação afetam apenas a exibição.

Por exemplo, um frete de R$ 1.000,00 com R$ 700,00 de despesas e um recebimento de R$ 400,00 deixa R$ 600,00 a receber. Com o retorno registrado, o resultado é de R$ 300,00 e a margem é de 30%. Quitar o saldo mantém esse resultado.

## Análise da operação

Abra **Análises** para conferir as viagens com retorno nos últimos 365 dias. Os cartões abrem as listas de desvios, rotas, caminhões e motoristas. O cálculo exige saída e retorno registrados em ordem cronológica. Viagens abertas ou canceladas e despesas estornadas ficam fora da análise.

![Consulta de caminhões e comparação de despesas e abastecimentos em uma operação simulada](docs/analises.png)

### Como interpretar os resultados

| Indicador | Critério |
| --- | --- |
| Custo estimado | Mediana das últimas 3 a 10 viagens na mesma direção com despesas lançadas. Abaixo de três observações, a tela indica histórico insuficiente. |
| Despesa fora do padrão | Total da viagem mais de 30% acima da mediana da rota. |
| Consumo acima do histórico | Litros abastecidos por 100 km mais de 20% acima da mediana do mesmo caminhão na mesma rota. Exige distância e litros positivos. |
| Prejuízo recorrente | Resultado negativo em pelo menos duas das últimas três viagens da rota com frete e despesas. Exige três resultados. |
| Resultado por caminhão | Frete menos despesas, em ordem decrescente de resultado acumulado. Para evitar favorecer veículos sem lançamentos, apenas viagens com frete e despesas entram na comparação. O Financeiro também contabiliza viagens concluídas com frete e sem despesas. |
| Motoristas | Viagens, quilômetros medidos e proporção de retornos no prazo. O agrupamento usa o identificador do motorista na saída. Viagens sem identificação ficam fora da lista. A pontualidade usa apenas prazos informados pela equipe. |

Cada desvio compara a viagem com as últimas 3 a 10 observações válidas que já tinham terminado antes da saída. Por exemplo, com mediana de R$ 1.000,00, uma despesa total de R$ 1.300,00 fica no limite e R$ 1.300,01 gera alerta. A tela informa o valor, a referência e a quantidade de viagens. Clique na placa para conferir os lançamentos.

Os alertas orientam a conferência. O volume abastecido pode diferir do combustível consumido. Carga, nível inicial do tanque, condições de trânsito e despesas ainda não registradas podem afetar as comparações. A estimativa considera o histórico da rota, sem ajustar o custo pelo peso informado na busca.

### Escolher caminhão

Informe o peso em kg e, se houver histórico, selecione uma rota. A consulta considera veículos disponíveis no pátio, com capacidade suficiente, motorista com CNH válida, hodômetro e próxima revisão informados. Exclui caminhões em carga ou descarga, com carga não liberada, viagem aberta, manutenção em andamento ou preventiva vencida.

Com pelo menos três distâncias válidas na rota, o veículo precisa ter mais quilômetros até a revisão do que a mediana das últimas dez medições. Sem essa referência, confira a distância antes de sair. As três primeiras sugestões seguem esta ordem de prioridade.

1. Mais de 500 km até a revisão preventiva.
2. Menor custo mediano do caminhão na rota, quando existem pelo menos três registros. Os veículos sem estimativa vêm depois dentro do mesmo grupo de manutenção.
3. Mais viagens na rota, menor capacidade suficiente e, em caso de empate, menor identificador.

Operadores e administradores podem abrir a placa no pátio. A consulta não reserva o veículo. As validações do planejamento e da saída continuam valendo. O gestor pode simular a escolha em modo de consulta.

## Motoristas e manutenção

Em **Motoristas**, cadastre o nome e a validade da CNH. Selecione **Vincular** para atribuir um caminhão livre ou use **Editar cadastro** na frota para substituir o motorista. Cada motorista fica vinculado a um caminhão por vez. A saída registra o nome na viagem e impede a troca até o retorno.

Na atualização, o sistema cria um cadastro separado para cada caminhão com nome de motorista preenchido. Isso preserva homônimos. Preencha a validade em **Motoristas → Editar** antes da próxima saída. O TruckYard usa a data informada pela equipe e o calendário de São Paulo. A data de vencimento está incluída no período de validade. O aviso começa 30 dias antes.

Em **Manutenção**, use **Atualizar km** para informar a leitura do hodômetro e a quilometragem da próxima preventiva. O controle depende dessas leituras manuais. O aviso aparece quando faltam até 500 km. A leitura não pode diminuir.

![Plano de manutenção com quilometragem, próximas revisões e serviços em andamento](docs/manutencao.png)

- A manutenção aberta ou a preventiva vencida bloqueia o planejamento e a saída. Uma viagem já planejada fica preservada.
- A saída exige motorista vinculado e CNH válida. O retorno continua disponível se a CNH ou a revisão vencer durante a viagem.
- Ao concluir uma preventiva, informe a próxima revisão acima da leitura atual. Uma corretiva preserva o prazo da preventiva. Consulte **Histórico** para conferir os serviços, as datas e as leituras por veículo.

## Consulta da frota e desempenho

**Pátio**, **Frota** e **Em trânsito** exibem 25 veículos por página. A busca considera a placa com ou sem separadores e o nome do motorista. Os cartões mostram os totais da operação mesmo quando há filtros. **Registrar entrada** pesquisa entre todos os veículos fora do pátio, exceto aqueles em manutenção.

`GET /api/trucks/page?scope=yard&status=Loading&page=1&size=25&q=ABC` aceita `scope` igual a `all`, `yard`, `transit` ou `outside`. A resposta inclui `items`, `total` filtrado, `page`, `size` e `totals` globais. A página começa em 1, o tamanho máximo é 100 e uma página além do fim retorna a última disponível. O endpoint `/api/trucks/overview` continua disponível para a visão completa usada pelo painel, motoristas e manutenção.

Em **Administração → Desempenho da API**, clique em **Atualizar métricas** para consultar o volume de requisições, os tempos médio e máximo, as chamadas de pelo menos 500 ms e as respostas 4xx e 5xx. Os contadores de `/api/admin/performance` ficam em memória, são restritos a administradores e reiniciam com o processo.

## Indicadores e previsões

O **Pátio** mostra o tempo desde a entrada e a duração do carregamento em andamento. Cada início de carga abre uma medição. Finalizar a operação, trocar de situação ou confirmar a saída encerra a medição. A migração recupera permanências com base nas entradas e saídas registradas. Cargas antigas sem horário de início ficam fora das médias.

Ao planejar uma viagem, informe o retorno previsto ou deixe o campo vazio. Na saída, o sistema usa a mediana das últimas dez viagens concluídas com a mesma origem e destino, duração positiva e saída confirmada no histórico. Se a rota ainda não tiver dados suficientes para uma medição, a viagem fica sem previsão. Para informar ou ajustar o horário de uma viagem aberta, clique na placa e em **Definir retorno**.

No **Painel**, selecione uma faixa do gráfico **Distribuição da frota** ou use Tab e Enter na legenda para filtrar os veículos. **Pátio livre** inclui apenas quem está no pátio sem carga ou descarga em andamento. **Total no pátio** inclui também os veículos nessas duas operações.

O **Painel** destaca as viagens que passaram da previsão e ainda não retornaram. Clique no aviso para consultar a viagem. Após uma alteração, o servidor avisa as telas de operação conectadas pelo SignalR. O navegador agrupa avisos próximos, aguarda o fechamento de formulários e consulta a API ao voltar para a aba. Como garantia, ele também confere os dados a cada dois minutos com a conexão ativa ou a cada 30 segundos se a conexão cair.

Em **Relatórios**, escolha as datas inicial e final ou os atalhos de hoje, 7 e 30 dias. As datas incluem os dois dias no fuso do navegador. Entradas e saídas contam na data do movimento. As médias incluem a duração inteira de cada permanência e carregamento encerrado no período. Atrasos comparam o retorno efetivo à última previsão registrada. O CSV traz os resultados por placa com durações em segundos.

### Ocupação e entregas

Em **Painel → Relatórios por período**, os indicadores de expedição consideram a data da saída. A API `GET /api/dashboard/report?from=…&until=…` recebe os instantes de início inclusivo e fim exclusivo e devolve o resumo em `dispatch`.

| Indicador | Como interpretar |
| --- | --- |
| Ocupação na saída | Soma dos pesos transportados dividida pela soma das capacidades das saídas medidas. Uma saída com 100 kg de 100 kg e outra vazia de 900 kg resultam em 10% de ocupação. A conta inclui cargas avulsas a bordo. |
| Entregas | Cada carga vinculada a uma viagem que saiu no período conta uma vez, independentemente de quantas NF-e possui. O painel mostra a participação de completas, parciais, recusas, devoluções e pendentes no total de cargas vinculadas. |
| Pendências | Uma carga sem resultado permanece pendente mesmo após o retorno. Registrar a entrega depois atualiza o período da saída. Cargas avulsas, viagens planejadas e canceladas ficam fora dos percentuais de entrega. |

O traço indica que faltam medições. Em **Resultado das entregas**, selecione uma categoria para ver as saídas com pelo menos uma carga naquela situação. Uma viagem com duas entregas parciais soma duas cargas no gráfico e aparece uma vez no histórico.

Em **Histórico de saídas**, combine o resultado com os filtros de veículo e motorista. Clique na rota para abrir a viagem e seus documentos. Os filtros se aplicam ao histórico e ao **CSV de saídas**, que inclui todas as páginas filtradas. O resumo do período e o **CSV por veículo** mantêm a visão geral da operação.

![Relatório com dados de demonstração, 12 saídas, 76% de ocupação e 24 cargas por resultado de entrega](docs/indicadores.png)

## Auditoria da operação

Em **Auditoria**, o administrador pode filtrar por placa atual ou anterior, responsável, número da viagem e período. Abra um evento para conferir o horário, os valores anteriores e novos e a justificativa, quando houver. O atalho nos detalhes de um caminhão acompanha o veículo pelo identificador, inclusive após uma mudança de placa.

A aplicação registra alterações de cadastro, situação, movimentações, viagens, previsões, cargas, documentos, contas e unidade. O responsável vem da sessão. A auditoria registra a troca de senha sem guardar seu conteúdo. O registro e a alteração de dados usam a mesma transação. O histórico começa na instalação desta versão.

![Consulta de auditoria por responsável com as alterações de uma viagem e o motivo do atraso](docs/auditoria.png)

- **Atrasos** exigem um motivo ao registrar o retorno ou reagendar uma previsão já vencida depois da saída.
- **Cancelamentos** estão disponíveis antes da partida. Abra a placa, escolha **Cancelar viagem** e informe o motivo. O veículo permanece no pátio e pode receber uma nova rota. As cargas e notas continuam na viagem cancelada, que fica disponível no painel e não entra na contagem de retornos.
- Os motivos ficam na auditoria restrita ao administrador. Operadores e gestores podem consultar o estado da viagem no painel.

## Decisões técnicas

| Decisão | Motivo e consequência |
| --- | --- |
| Sessões por navegador | O [registro de sessões](TruckYard/Security/BrowserSessions.cs) funciona em memória em uma única instância. A [validação do cookie](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/cookie?view=aspnetcore-10.0) confere conta, perfil, versão de segurança e sessão a cada requisição. A validade máxima é de oito horas. Reiniciar o servidor exige novo login. Uma implantação com réplicas precisará compartilhar o registro. |
| Recuperação de conta | A [recuperação](TruckYard/Security/AccountRecovery.cs) usa o provedor de tokens do ASP.NET Core Identity. A rotação do marcador de segurança invalida códigos antigos. A validação e a troca de senha usam a mesma transação para que apenas uma confirmação concorrente tenha efeito. |
| Análise da operação | A [consulta](TruckYard/Data/InsightsQuery.cs) reconstrói o histórico em cada leitura e usa uma transação para consultar rota e frota juntas. A [comparação](TruckYard/Models/TravelAlert.cs) mantém até dez valores por grupo e usa a mediana para limitar o efeito de extremos. Estornos e lançamentos tardios atualizam os resultados, inclusive os alertas antigos. |
| Integridade financeira | O [serviço de fretes](TruckYard/Services/FreightService.cs) verifica o saldo e grava o recebimento na mesma transação. Índices únicos protegem a operação e a referência normalizada entre usuários. Um reenvio idêntico devolve o recebimento original mesmo após quitação. O índice de comprovantes considera só despesas ativas. |
| Rentabilidade | O [cálculo decimal](TruckYard/Models/Finance.cs) distingue frete ausente de resultado zero. A [consulta](TruckYard/Data/FinanceQuery.cs) agrupa por ID do caminhão e pela direção da rota. O painel anual carrega as viagens do período e pagina a lista no navegador. |
| Consulta da frota | [FleetQuery](TruckYard/Data/FleetQuery.cs) ordena por última atualização e desempata por ID. Três índices atendem à ordenação geral, à presença no pátio e à situação. Uma transação de leitura mantém os totais e a página na mesma versão do SQLite. A busca por trecho pode percorrer toda a tabela. |
| Atualização entre sessões | O [hub autenticado](TruckYard/Api/YardHub.cs) emite um aviso sem dados do veículo após gravações bem-sucedidas. Cada cliente refaz a consulta com seus próprios filtros e permissões. Os avisos são locais à instância. |
| Navegação e temas | O React Router mantém os endereços existentes e permite usar Voltar e Avançar sem recarregar a aplicação. [Variáveis CSS](frontend/src/styles/theme.css) centralizam cores, espaçamento e foco. A preferência de tema fica no navegador e acompanha as abas abertas. |
| Gráficos interativos | O [mesmo componente](frontend/src/Breakdown.tsx) apresenta frota e entregas em SVG. A legenda usa botões com nome, valores e estado de seleção para permitir a consulta por teclado e sem depender das cores. |
| React com TypeScript estrito | As [telas](frontend/src/main.tsx) são carregadas sob demanda. Componentes e hooks [compartilhados](frontend/src/shared.tsx) tratam formulários, estados de envio e cancelamento de consultas antigas. |
| Vite e ASP.NET Core 10 no mesmo serviço | O servidor mantém os endereços `.html` e autoriza o acesso por perfil. O [cliente HTTP](frontend/src/api.ts) usa o cookie da sessão e envia o token antifalsificação nas gravações, inclusive no envio de documentos. |
| EF Core e SQLite em volume persistente | Simplificam a instalação em uma unidade. O SQLite serializa as escritas. Uma expansão para várias instâncias exigiria rever o banco e o armazenamento de anexos. |
| Chave de placa calculada e dois índices únicos | [PlateKey](TruckYard/Data/AppDbContext.cs) ignora hífens, espaços e diferenças de caixa. O índice parcial de viagens usa `TruckId` quando `CompletedAt` e `CancelledAt` são nulos. As restrições continuam valendo para gravações diretas no SQLite. |
| Controle de concorrência | A API exige a versão que o operador consultou. Planejar ou cancelar uma viagem também atualiza a versão do caminhão. Uma confirmação desatualizada gera HTTP 409 e exige nova conferência. |
| Reenvio de planejamento e movimentação | Cada ação recebe um UUID. A API devolve o registro original para uma repetição idêntica e recusa dados diferentes com a mesma chave. Após confirmar o número do registro, o React consulta novamente a frota. |
| Conferência da viagem dentro da transação | A API compara os identificadores da viagem e do motorista e a situação com o banco antes de editar ou movimentar o caminhão. Zero indica ausência de vínculo. Omitir a confirmação gera HTTP 400. |
| Dados preservados na saída | A mesma transação registra a placa, o motorista e seu identificador, a viagem, o peso validado e a capacidade. O [relatório de expedição](TruckYard/Data/DispatchReport.cs) mantém os valores após edições de cadastro e distingue motoristas homônimos. |
| Anexos fora da pasta pública | O servidor gera um nome de armazenamento independente do nome original. O download exige autenticação. Se a gravação for recusada, a aplicação remove o arquivo recém-enviado. O backup reúne o banco e os arquivos vinculados na mesma cópia. |

### Atualização de bases antigas

A migração de expedição vincula uma saída antiga à viagem apenas quando há uma correspondência única por veículo e horário de partida. Quando disponível, usa o nome do motorista registrado na viagem. Sem identificador histórico, a saída aparece em **Sem identificação**. A placa atual identifica movimentos antigos sem placa preservada. Saídas sem peso ou capacidade registrados ficam fora da taxa de ocupação.

Antes de atualizar uma base existente, salve uma cópia dos volumes e confira se há placas equivalentes. A consulta abaixo pode ser executada no SQLite da versão anterior.

```sql
SELECT upper(replace(replace(Plate, '-', ''), ' ', '')) AS chave,
       group_concat(Id) AS cadastros
FROM Trucks
GROUP BY chave
HAVING count(*) > 1;
```

Se a consulta retornar linhas, confira os cadastros e os históricos antes de atualizar. A migração interrompe a criação do índice quando encontra duplicidade e preserva os registros para revisão. O cadastro aceita identificadores alfanuméricos de demonstração como `DEMO-01` e não certifica o padrão oficial de emplacamento.

A migração de presença corrige situações incompatíveis em bases antigas. Quando um veículo em trânsito tem uma viagem aberta sem partida registrada, a última atualização do veículo fornece uma estimativa do horário, se disponível. O histórico de movimentos é preservado.

### Responsabilidades da aplicação

O [guia de arquitetura](docs/arquitetura.md) mostra o fluxo das consultas e gravações e detalha o que acontece quando a portaria reenvia uma saída após perder a resposta.

[TrucksController](TruckYard/Controllers/TrucksController.cs) encaminha as leituras para [FleetQuery](TruckYard/Data/FleetQuery.cs) e o cadastro para [TruckService](TruckYard/Services/TruckService.cs). A portaria e a edição de situação usam [MovementService](TruckYard/Services/MovementService.cs) para validar as movimentações, registrar o peso na saída e liberar as cargas no retorno. Se a gravação falhar, os dados da operação e os eventos de auditoria são revertidos juntos.

A [sugestão de caminhões](docs/arquitetura.md#sugestão-de-caminhões-por-rota) filtra a rota no SQLite antes de carregar o histórico. Os relatórios de Custos, Financeiro e Análises usam [usePagedSearch](frontend/src/usePagedSearch.ts) para pesquisar e paginar os dados já recebidos. A frota continua paginada no servidor para limitar o volume transferido.

A API responde a erros com `application/problem+json`. O campo `status` corresponde ao código HTTP, `detail` traz a mensagem para o usuário e `traceId` identifica a requisição. A interface usa `code` para decidir quando solicitar o motivo do atraso (`delay_reason`). Erros de validação do modelo também incluem `errors` por campo.

## Testes e entrega

A estratégia de testes parte dos riscos da operação. A cobertura ajuda a localizar trechos sem execução. Os cenários abaixo verificam o resultado persistido e o que o operador vê.

| Camada | Risco coberto | Referência |
| --- | --- | --- |
| Unidade | Placas equivalentes, presença no pátio e distinção entre viagem ausente e viagem alterada | [Placas](TruckYard/tests/TruckYard.Tests/LicensePlateTests.cs), [planejamento](TruckYard/tests/TruckYard.Tests/TripPlanningTests.cs) e [movimentos](TruckYard/tests/TruckYard.Tests/MovementRulesTests.cs) |
| SQLite | Índices de unicidade, atualização de bases antigas e reversão em caso de falha | [Restrições e migração](TruckYard/tests/TruckYard.Tests/DispatchTests.cs) e [transações](TruckYard/tests/TruckYard.Tests/YardPersistenceTests.cs) |
| API com banco temporário | Disputa por uma viagem, telas desatualizadas, duas entregas simultâneas, integridade dos downloads e proteção de registros avulsos | [Expedição](TruckYard/tests/TruckYard.Tests/DispatchTests.cs) e [documentos](TruckYard/tests/TruckYard.Tests/DocumentApiTests.cs) |
| Segurança | Sessões por conta, bloqueio entre navegadores, recuperação concorrente e permissões de monitoramento | [Segurança](TruckYard/tests/TruckYard.Tests/SecurityTests.cs) e [perfis](TruckYard/tests/TruckYard.Tests/AccessTests.cs) |
| Análises | Limites dos alertas, ordem temporal, homônimos, amostra insuficiente, manutenção e disponibilidade | [Análises e sugestões](TruckYard/tests/TruckYard.Tests/InsightsTests.cs) |
| Financeiro | Recebimentos simultâneos, virada de ano, margem ponderada, estorno, permissões, auditoria e migração de despesas | [Fretes e recebimentos](TruckYard/tests/TruckYard.Tests/FinanceTests.cs) |
| Custos | Limites de valores e litros, reenvio simultâneo, comprovantes entre contas, hodômetro, migração e índices ponderados | [Custos de viagem](TruckYard/tests/TruckYard.Tests/CostTests.cs) |
| Central de pendências | Entregas após o retorno, viagens canceladas, validade da CNH, busca e paginação | [Consultas operacionais](TruckYard/tests/TruckYard.Tests/OperationsQueryTests.cs) |
| Portaria | Edição de situação e movimentação direta, CNH vencida, peso no limite e liberação das cargas | [Transições do pátio](TruckYard/tests/TruckYard.Tests/YardTransitionTests.cs) |
| Planejamento | Proximidade, cidades ambíguas, notas agrupadas, ocupação, restrições e margem | [Simulação e API](TruckYard/tests/TruckYard.Tests/DispatchPlannerTests.cs), [histórico](TruckYard/tests/TruckYard.Tests/QueryTests.cs) e [interface](frontend/src/yard/DispatchPanel.test.tsx) |
| Importação de NF-e | Endereços, pesos parciais, reenvio simultâneo, alterações na viagem, falha na segunda nota e reversão do lote | [API e leitor](TruckYard/tests/TruckYard.Tests/InvoiceImportTests.cs) e [prévia](frontend/src/yard/invoices.test.ts) |
| Concorrência e limites | Reenvio simultâneo, contas distintas, capacidade acumulada, NF-e repetida e saldo de uma entrega parcial | [Integridade das cargas](TruckYard/tests/TruckYard.Tests/LoadIntegrityTests.cs) e [entregas](TruckYard/tests/TruckYard.Tests/DeliveryTests.cs) |
| Indicadores | Capacidades diferentes, saídas vazias, períodos sem dados, homônimos, entregas tardias e vínculos históricos ambíguos | [Relatório de expedição](TruckYard/tests/TruckYard.Tests/DispatchReportTests.cs) |
| Contrato da API | Confirmações incompletas, estados iniciais indevidos, edição simultânea de motorista, manutenção e migração de versões | [Contrato de operações](TruckYard/tests/TruckYard.Tests/OperationContractTests.cs) |
| Planejamento | Proximidade, cidades ambíguas, notas agrupadas, ocupação, restrições e margem | [Simulação e API](TruckYard/tests/TruckYard.Tests/DispatchPlannerTests.cs), [histórico](TruckYard/tests/TruckYard.Tests/QueryTests.cs) e [interface](frontend/src/yard/DispatchPanel.test.tsx) |
| Importação de NF-e | Endereços, pesos parciais, reenvio simultâneo, alterações na viagem, falha na segunda nota e reversão do lote | [API e leitor](TruckYard/tests/TruckYard.Tests/InvoiceImportTests.cs) e [prévia](frontend/src/yard/invoices.test.ts) |
| Concorrência e limites | Duas contas alteram o mesmo cadastro, uma saída chega após o retorno e o login atinge a cota | [Confiabilidade](TruckYard/tests/TruckYard.Tests/ReliabilityTests.cs) |
| Consultas SQLite | Leituras redundantes, exclusão com vínculos, sentido da rota e histórico acima de dez viagens | [Consultas da frota](TruckYard/tests/TruckYard.Tests/QueryTests.cs) |
| Monitoramento | Cancelamento pelo cliente, erros registrados em duplicidade e dados privados nos logs | [Métricas da API](TruckYard/tests/TruckYard.Tests/MonitoringTests.cs) |
| Recuperação | Banco e anexos, retenção, cópias corrompidas, destino ocupado e indisponibilidade da unidade | [Backups e disponibilidade](TruckYard/tests/TruckYard.Tests/BackupTests.cs) |
| React e API | Reenvio após falha de rede, justificativa de atraso, limites e cancelamento de consultas | [Formulário de movimentação](frontend/src/yard/MovementForm.test.tsx) e [cliente HTTP](frontend/src/api.test.ts) |
| React e TypeScript | Navegação por perfil, temas, seleção nos gráficos, envio repetido, respostas fora de ordem, token da sessão, períodos e exportação CSV | [Componentes e hooks](frontend/src/ui.test.tsx) e [formatação](frontend/src/format.test.ts) |
| Docker e navegador | Sessão, persistência entre requisições, edição da placa, importação de XML, anexos e entrega parcial após o retorno | [Integração HTTP](scripts/Test-Integration.ps1) e [Playwright](scripts/test_ui.py) |

A CI verifica a formatação dos arquivos TypeScript com Prettier, confere os tipos, compila o frontend e roda os testes do Vitest com React Testing Library. A análise do .NET 10 trata os avisos das regras recomendadas como erros. Execute as mesmas etapas com Docker.

```sh
docker build --target frontend-tests --output type=cacheonly .
```

Para validar o frontend localmente, execute `npm run format:check`, `npm test` e `npm run build` na pasta `frontend` após `npm ci`. O comando `npm run check` verifica apenas os tipos.

```sh
docker build --target analysis --output type=cacheonly .
```

```sh
docker build --target tests .
```

A suíte xUnit cobre regras de negócio, consultas, transações em SQLite em memória e chamadas HTTP com banco e anexos temporários. Para gerar o mesmo relatório de cobertura da CI, execute na raiz do repositório e abra `TruckYard/TestResults/coverage/index.html`.

```sh
docker build --target coverage --output type=local,dest=TruckYard/TestResults/coverage .
python scripts/check_coverage.py TruckYard/TestResults/coverage/Cobertura.xml
```

A CI executa [npm audit](https://docs.npmjs.com/cli/v11/commands/npm-audit/) e [NuGet Audit](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages) antes da compilação. Verifica dependências diretas e transitivas do frontend, da aplicação e dos testes .NET. Avisos de gravidade alta e crítica e falhas de consulta das fontes interrompem a validação. Para repetir localmente sem reutilizar resultados de auditoria, execute o comando abaixo.

```powershell
docker build --no-cache-filter audit-ui,audit-dotnet --target dependency-audit --output type=cacheonly .
```

No GitHub Actions, o resumo da execução mostra a cobertura da suíte xUnit. O artefato `cobertura-xunit` contém o HTML por classe e o XML Cobertura. A medição exclui as migrações geradas pelo EF Core. Depois de disponibilizar o relatório, a CI [exige pelo menos 95% de cobertura de linhas](scripts/check_coverage.py) com base nas contagens do XML, sem arredondamento. A cobertura de ramificações também aparece no relatório. O roteiro de integração do Docker Compose também verifica a abertura e o encerramento das medições, a previsão e os totais do relatório.

O roteiro de integração cria um administrador com senha aleatória e exige uma instância descartável sem contas. Em PowerShell 7, use um projeto Compose separado. O último comando remove apenas os volumes desse teste.

```powershell
& {
    $project = "truckyard-test-" + [guid]::NewGuid().ToString("N")
    $oldPort = $env:TRUCKYARD_PORT
    $env:TRUCKYARD_PORT = "18080"
    try {
        docker compose -p $project up --build -d
        if ($LASTEXITCODE -ne 0) { throw "Falha ao subir a aplicação" }
        ./scripts/Test-Integration.ps1 -Base http://localhost:18080 -Project $project
    } finally {
        docker compose -p $project down -v
        $env:TRUCKYARD_PORT = $oldPort
    }
}
```

### Teste de carga

Com Docker e Python 3.13, execute na raiz do projeto.

```sh
python scripts/test_load.py --trucks 5000 --requests 30 --workers 4
```

O [teste](scripts/test_load.py) cria uma instância temporária com veículos, motoristas, viagens e intervalos simulados. Aquece cada consulta, verifica o número de registros e mede os bytes do JSON, a mediana e o percentil 95 do tempo até receber a resposta completa. A CI usa 2 mil veículos e oito consultas por cenário. Os oito cenários incluem as pendências, a busca por placa e rota e o histórico. Com 30 consultas e um aquecimento por cenário, o teste padrão faz 248 leituras, abaixo da cota de 300 leituras por minuto da conta. Os tempos dependem da máquina e da concorrência. O teste exercita leituras autenticadas e não mede a capacidade de gravação do SQLite.

Para medir as sugestões de caminhões, simule 200 veículos com dez viagens cada em 20 rotas. O teste confere a ordem dos três veículos sugeridos, a quantidade de viagens e as medianas de distância e custo. O tempo de resposta é informativo.

```sh
python scripts/test_load.py --suggestions --trucks 200 --requests 40 --workers 4
```

### Teste de interface

O Playwright inicia um projeto Compose com volumes próprios e porta aleatória. Ele cadastra o administrador, um motorista e um caminhão em carregamento, verifica o aviso de placa repetida, importa uma NF-e, anexa dois comprovantes e confere o saldo da entrega parcial após o retorno. Também acompanha a atualização do pátio em um segundo contexto de navegador, valida o menu em tela pequena, a persistência do tema, a navegação sem recarregamento, os filtros dos gráficos e o CSV, conclui uma manutenção, filtra eventos da auditoria e consulta o painel como gestor. No financeiro, registra o frete, recebe em duas parcelas, confere o CSV e estorna uma despesa. Em Análises, verifica o limite de capacidade, repete a busca, abre o veículo sugerido e confere o acesso de leitura. O teste encerra uma segunda sessão e recupera a conta do gestor. Ao final, valida e restaura uma cópia em outro projeto Compose, confirma o login, recupera a conta administrativa pelo console, altera a senha, verifica o saldo, o resultado e os recebimentos, consulta os documentos e compara o conteúdo de um anexo. Na cópia restaurada, testa a prévia de NF-e em tela de 360 px, o preenchimento manual de peso, o limite de capacidade e o download do XML importado. As duas instâncias e seus volumes são removidos após o teste.

O roteiro também testa a busca rápida pelo teclado, a recuperação do foco ao fechar a janela, os atalhos permitidos ao gestor e a ausência de rolagem horizontal na busca e no histórico em larguras de 320, 390 e 768 pixels.

Com o Docker em execução, use um ambiente virtual Python 3.13 e rode na raiz do repositório.

```sh
python -m pip install -r scripts/requirements-ui.txt
python -m playwright install chromium
python scripts/test_ui.py
```

No Windows com o Microsoft Edge instalado, é possível dispensar o download do Chromium definindo `$env:PLAYWRIGHT_CHANNEL = "msedge"` no PowerShell antes do teste.

### Entrega

O [fluxo do GitHub Actions](.github/workflows/truckyard.yml) valida pull requests, pushes na main e tags de versão. Uma tag como `v1.0.0` também publica a imagem validada pelo fluxo em `ghcr.io/derickdutradev/truckyard:v1.0.0`. A implantação pública depende da escolha de hospedagem e armazenamento persistente.

## Créditos

A tela de entrada usa uma [fotografia de Quintin Gellar](https://www.pexels.com/photo/white-volvo-semi-truck-on-side-of-road-2199293/). Os arquivos de [Manrope](frontend/public/assets/manrope-LICENSE.txt) e [Bootstrap Icons](frontend/public/assets/icons-LICENSE.txt) são servidos localmente.
