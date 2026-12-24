# TruckYard

[![Integração contínua](https://github.com/DerickDutraDev/Gerenciamento-Caminh-o-CDRS/actions/workflows/truckyard.yml/badge.svg?branch=main)](https://github.com/DerickDutraDev/Gerenciamento-Caminh-o-CDRS/actions/workflows/truckyard.yml)

Aplicação de portaria para registrar entradas e saídas pela placa, consultar o pátio e acompanhar cargas e documentos de cada veículo. A interface usa HTML e JavaScript, a API usa ASP.NET Core 10 e o banco é SQLite.

![Pátio com veículos em carga, em descarga e com viagem planejada](docs/patio.png)

## Executar com Docker

Com Docker e Compose disponíveis, execute na raiz do repositório:

```sh
git clone https://github.com/DerickDutraDev/Gerenciamento-Caminh-o-CDRS.git
cd Gerenciamento-Caminh-o-CDRS
docker compose up --build -d
```

Abra o [TruckYard](http://localhost:8080). O Compose escuta na interface local e usa a porta definida em `TRUCKYARD_PORT` ou 8080. A aplicação executa as migrações na inicialização. Os volumes `dados` e `notas` armazenam o SQLite, as chaves de sessão e os anexos.

### Primeiro acesso

Na primeira execução, inclusive ao atualizar uma instalação sem usuários, execute na pasta do projeto:

```sh
docker compose exec web cat /app/data/first-access.txt
```

Cole o código na tela de primeiro acesso e escolha o usuário e a senha do administrador. A senha exige pelo menos 12 caracteres, com maiúsculas, minúsculas e números. Se o contêiner reiniciar antes do cadastro, consulte o novo código. Após a criação da conta, o código é removido.

### Perfis de acesso

| Perfil | Permissões |
| --- | --- |
| Gestor | Consulta a frota, os motoristas, as manutenções, as viagens, as cargas, os documentos e os relatórios. |
| Operador | Também gerencia caminhões, motoristas, quilometragem e serviços, registra movimentações, planeja viagens e inclui cargas e notas. |
| Administrador | Também remove caminhões sem histórico, acessa o [Swagger](http://localhost:8080/swagger), configura a unidade, gerencia os usuários e consulta a auditoria. |

Em **Administração**, crie contas, altere perfis, desative acessos ou redefina senhas. A alteração do perfil, a desativação ou a redefinição de senha invalida as sessões da conta na próxima requisição. Cada pessoa pode alterar a própria senha no menu de navegação.

A API usa cookies de sessão. Consulte `GET /api/session` e envie o campo `token` no cabeçalho `X-CSRF-TOKEN` das operações de escrita, mantendo os cookies. Depois de entrar com `POST /api/session/login` (campos `username` e `password`), consulte a sessão de novo para obter o token autenticado. O painel e o Swagger fazem isso automaticamente.

## Demonstração

1. Em **Motoristas**, cadastre um motorista de demonstração com a validade da CNH no futuro. No **Pátio**, abra **Novo caminhão**, informe a placa DEMO-01 e o modelo e selecione o motorista. Mantenha a situação inicial **Fora do pátio**.
2. Em **Frota**, clique em **Entrada** ao lado da placa e confirme. Em **Pátio**, clique na placa e escolha **Carregar**.
3. Clique em **Planejar viagem** e informe Campinas como origem e Santos como destino. Abra a placa novamente para **Adicionar carga**. Em **Cargas e documentos**, anexe uma nota de exemplo.
4. No **Pátio**, clique em **Iniciar viagem** e confira motorista e destino. Ao confirmar a saída, o caminhão deixa o pátio e aparece em **Em trânsito**.
5. Quando o veículo voltar, use **Retorno** e confirme. No **Painel**, busque a placa e selecione a viagem concluída para consultar horários, cargas e notas.

![Painel com a distribuição da frota, últimas movimentações e consulta de viagens por placa](docs/historico.png)

## Motoristas e manutenção

Em **Motoristas**, cadastre o nome e a validade da CNH. Selecione **Vincular** para atribuir um caminhão livre ou use **Editar cadastro** na frota para substituir o motorista. Cada motorista fica vinculado a um caminhão por vez. A saída registra o nome na viagem e impede a troca até o retorno.

Na atualização, o sistema cria um cadastro separado para cada caminhão com nome de motorista preenchido. Isso preserva homônimos. Preencha a validade em **Motoristas → Editar** antes da próxima saída. O TruckYard usa a data informada pela equipe e o calendário de São Paulo. A data de vencimento está incluída no período de validade. O aviso começa 30 dias antes.

Em **Manutenção**, use **Atualizar km** para informar a leitura do hodômetro e a quilometragem da próxima preventiva. O controle depende dessas leituras manuais. O aviso aparece quando faltam até 500 km. A leitura não pode diminuir.

![Plano de manutenção com quilometragem, próximas revisões e serviços em andamento](docs/manutencao.png)

- A manutenção aberta ou a preventiva vencida bloqueia o planejamento e a saída. Uma viagem já planejada fica preservada.
- A saída exige motorista vinculado e CNH válida. O retorno continua disponível se a CNH ou a revisão vencer durante a viagem.
- Ao concluir uma preventiva, informe a próxima revisão acima da leitura atual. Uma corretiva preserva o prazo da preventiva. Consulte **Histórico** para conferir os serviços, as datas e as leituras por veículo.

## Indicadores e previsões

O **Pátio** mostra o tempo desde a entrada e a duração do carregamento em andamento. Cada início de carga abre uma medição. Finalizar a operação, trocar de situação ou confirmar a saída encerra a medição. A migração recupera permanências com base nas entradas e saídas registradas. Cargas antigas sem horário de início ficam fora das médias.

Ao planejar uma viagem, informe o retorno previsto ou deixe o campo vazio. Na saída, o sistema usa a mediana das últimas dez viagens concluídas com a mesma origem e destino, duração positiva e saída confirmada no histórico. Se a rota ainda não tiver dados suficientes para uma medição, a viagem fica sem previsão. Para informar ou ajustar o horário de uma viagem aberta, clique na placa e em **Definir retorno**.

O **Painel** destaca as viagens que passaram da previsão e ainda não retornaram. Clique no aviso para consultar a viagem. A lista é atualizada a cada 30 segundos enquanto a tela está ativa.

Em **Relatórios**, escolha as datas inicial e final ou os atalhos de hoje, 7 e 30 dias. As datas incluem os dois dias no fuso do navegador. Entradas e saídas contam na data do movimento. As médias incluem a duração inteira de cada permanência e carregamento encerrado no período. Atrasos comparam o retorno efetivo à última previsão registrada. O CSV traz os resultados por placa com durações em segundos.

## Auditoria da operação

Em **Auditoria**, o administrador pode filtrar por placa atual ou anterior, responsável, número da viagem e período. Abra um evento para conferir o horário, os valores anteriores e novos e a justificativa, quando houver. O atalho nos detalhes de um caminhão acompanha o veículo pelo identificador, inclusive após uma mudança de placa.

A aplicação registra alterações de cadastro, situação, movimentações, viagens, previsões, cargas, documentos, contas e unidade. O responsável vem da sessão. A auditoria registra a troca de senha sem guardar seu conteúdo. O registro e a alteração de dados usam a mesma transação. O histórico começa na instalação desta versão.

![Consulta de auditoria por responsável com as alterações de uma viagem e o motivo do atraso](docs/auditoria.png)

- **Atrasos** exigem um motivo ao registrar o retorno ou reagendar uma previsão já vencida depois da saída.
- **Cancelamentos** estão disponíveis antes da partida. Abra a placa, escolha **Cancelar viagem** e informe o motivo. O veículo permanece no pátio e pode receber uma nova rota. As cargas e notas continuam na viagem cancelada, que fica disponível no painel e não entra na contagem de retornos.
- Os motivos ficam na auditoria restrita ao administrador. Operadores e gestores podem consultar o estado da viagem no painel.

## Organização da aplicação

Os controllers recebem as requisições, aplicam as políticas de acesso e fazem as consultas de leitura. Em [Services](TruckYard/Services), as operações de frota coordenam a transação do EF Core e chamam as regras de [Truck](TruckYard/Models/Truck.cs), [Trip](TruckYard/Models/Trip.cs) e [FleetService](TruckYard/Models/FleetService.cs). A edição de situação e o registro de movimentos passam pelo mesmo serviço. Se a gravação falhar, os dados da operação e os eventos de auditoria são revertidos juntos.

A API responde a erros com `application/problem+json`. O campo `status` corresponde ao código HTTP, `detail` traz a mensagem para o usuário e `traceId` identifica a requisição. A interface usa `code` para decidir quando solicitar o motivo do atraso (`delay_reason`). Erros de validação do modelo também incluem `errors` por campo.

## Testes e entrega

A CI trata os avisos das regras recomendadas do .NET 10 como erros e verifica a sintaxe dos módulos JavaScript. Para executar a análise de C# com Docker, use o comando abaixo.

```sh
docker build --target analysis --output type=cacheonly .
```

```sh
docker build --target tests .
```

A suíte xUnit cobre regras de negócio, consultas, transações em SQLite em memória e chamadas HTTP com banco e anexos temporários. Para gerar o mesmo relatório de cobertura da CI, execute na raiz do repositório e abra `TruckYard/TestResults/coverage/index.html`.

```sh
docker build --target coverage --output type=local,dest=TruckYard/TestResults/coverage .
```

No GitHub Actions, o resumo da execução mostra a cobertura da suíte xUnit. O artefato `cobertura-xunit` contém o HTML por classe e o XML Cobertura. A medição exclui as migrações geradas pelo EF Core. O roteiro de integração do Docker Compose também verifica a abertura e o encerramento das medições, a previsão e os totais do relatório.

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

### Teste de interface

O Playwright inicia um projeto Compose com volumes próprios e porta aleatória. Ele cadastra o administrador, um motorista e um caminhão em carregamento, verifica o aviso de placa repetida e acompanha a viagem até o retorno e a consulta do histórico. Ao terminar, remove a instância de teste e seus volumes.

Com o Docker em execução, use um ambiente virtual Python 3.13 e rode na raiz do repositório.

```sh
python -m pip install -r scripts/requirements-ui.txt
python -m playwright install chromium
python scripts/test_ui.py
```

No Windows com o Microsoft Edge instalado, é possível dispensar o download do Chromium definindo `$env:PLAYWRIGHT_CHANNEL = "msedge"` no PowerShell antes do teste.

### Entrega

O [fluxo do GitHub Actions](.github/workflows/truckyard.yml) valida pull requests, pushes na main e tags de versão. Uma tag como `v1.0.0` também publica a imagem validada pelo fluxo em `ghcr.io/derickdutradev/truckyard:v1.0.0`. A implantação pública depende da escolha de hospedagem e armazenamento persistente.

## Viagens

Cada caminhão pode ter uma viagem aberta. Planejar a rota mantém o veículo no pátio. A saída confirmada registra a partida e muda a situação para **Em trânsito** na mesma transação. A próxima entrada conclui a viagem. O total no pátio inclui os veículos em carga e descarga.

A tela confere se a viagem ainda é a mesma ao enviar uma movimentação, carga ou nota. Se outro operador mudou a viagem, a API recusa a operação. Registros feitos sem viagem aberta ficam em **Sem viagem vinculada**.

Ao atualizar uma instalação antiga, a migração corrige a presença de caminhões com situação incompatível. Para uma viagem aberta sem partida de um caminhão já em trânsito, usa a última atualização do veículo como horário estimado, quando disponível. A migração preserva o histórico de movimentações.

## Créditos

A tela de entrada usa uma [fotografia de Quintin Gellar](https://www.pexels.com/photo/white-volvo-semi-truck-on-side-of-road-2199293/). Os arquivos de [Manrope](TruckYard/wwwroot/assets/manrope-LICENSE.txt) e [Bootstrap Icons](TruckYard/wwwroot/assets/icons-LICENSE.txt) são servidos localmente.
