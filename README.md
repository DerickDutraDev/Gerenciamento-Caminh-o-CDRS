# TruckYard

[![Integração contínua](https://github.com/DerickDutraDev/Gerenciamento-Caminh-o-CDRS/actions/workflows/truckyard.yml/badge.svg?branch=main)](https://github.com/DerickDutraDev/Gerenciamento-Caminh-o-CDRS/actions/workflows/truckyard.yml)

Aplicação de portaria para registrar entradas e saídas pela placa, consultar o pátio e acompanhar cargas e documentos de cada veículo. A interface usa HTML e JavaScript, a API usa ASP.NET Core 10 e o banco é SQLite.

![Painel com um caminhão no pátio, detalhes da carga e histórico das movimentações de dois veículos de demonstração](docs/historico.png)

## Executar com Docker

Com Docker e Compose disponíveis, execute na raiz do repositório:

```sh
git clone https://github.com/DerickDutraDev/Gerenciamento-Caminh-o-CDRS.git
cd Gerenciamento-Caminh-o-CDRS
docker compose up --build -d
```

Abra o [pátio](http://localhost:8080), o [dashboard](http://localhost:8080/dashboard.html) ou o [Swagger](http://localhost:8080/swagger). A primeira execução aplica as migrações. Os volumes `dados` e `notas` preservam o banco e os anexos após `docker compose down`. A variável `TRUCKYARD_PORT` permite escolher outra porta local.

## Demonstração

1. Cadastre a placa DEMO-01, o modelo e o motorista com a situação Disponível.
2. Selecione DEMO-01 e registre a entrada. O veículo aparece no pátio.
3. Abra os detalhes, planeje uma viagem de Campinas a Santos e adicione uma carga. No dashboard, selecione o veículo e anexe um documento de exemplo.
4. Volte ao pátio, selecione a placa e registre a saída. Confirme o destino e confira a última movimentação no painel. Ao retornar, registre a entrada para concluir a viagem.
5. No painel, escolha **Toda a frota**, busque a placa e selecione a viagem para consultar a carga e baixar a nota. A opção **Sem viagem vinculada** reúne registros do veículo feitos fora de uma viagem.

Antes, o operador precisava informar o ID para registrar a entrada. Agora escolhe a placa e vê a ação disponível. A API também valida a presença do veículo e grava o movimento e o novo estado na mesma transação.

## Testes e entrega

```sh
docker build --target tests .
```

A suíte xUnit cobre regras de negócio, consultas, transações em SQLite em memória e chamadas HTTP com banco e anexos temporários. Para gerar o mesmo relatório de cobertura da CI, execute na raiz do repositório e abra `TruckYard/TestResults/coverage/index.html`.

```sh
docker build --target coverage --output type=local,dest=TruckYard/TestResults/coverage .
```

No GitHub Actions, o resumo da execução mostra a cobertura da suíte xUnit. O artefato `cobertura-xunit` contém o HTML por classe e o XML Cobertura. A medição exclui as migrações geradas pelo EF Core. O roteiro de integração do Docker Compose roda em uma etapa separada.

Para testar a integração, suba uma instância descartável e execute `pwsh -File scripts/Test-Integration.ps1`. O script cadastra dados de demonstração e verifica entradas, duplicidade, carga, saída e histórico pela API.

O GitHub Actions executa os testes em pull requests e pushes na main. Uma tag como `v1.0.0` também publica a imagem validada pelo fluxo em `ghcr.io/derickdutradev/truckyard:v1.0.0`. A implantação pública depende da escolha de hospedagem e armazenamento persistente.

## Viagens

Nos detalhes do caminhão no pátio, informe origem e destino para planejar uma viagem. Cada caminhão pode ter uma viagem aberta. A confirmação de saída mostra o destino e registra a partida. A próxima entrada conclui a viagem e libera o caminhão para outra. Cargas e notas adicionadas durante uma viagem aberta ficam vinculadas a ela. Registros anteriores continuam associados ao veículo.
