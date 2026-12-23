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
| Gestor | Consulta a frota, o histórico de viagens, as cargas e os documentos pelo painel. |
| Operador | Também cadastra e edita caminhões, registra movimentações, planeja viagens e inclui cargas e notas. |
| Administrador | Também remove caminhões sem histórico, acessa o [Swagger](http://localhost:8080/swagger), configura a unidade e gerencia os usuários. |

Em **Administração**, crie contas, altere perfis, desative acessos ou redefina senhas. A alteração do perfil, a desativação ou a redefinição de senha invalida as sessões da conta na próxima requisição. Cada pessoa pode alterar a própria senha no topo da tela.

A API usa cookies de sessão. Consulte `GET /api/session` e envie o campo `token` no cabeçalho `X-CSRF-TOKEN` das operações de escrita, mantendo os cookies. Depois de entrar com `POST /api/session/login` (campos `username` e `password`), consulte a sessão de novo para obter o token autenticado. O painel e o Swagger fazem isso automaticamente.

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

O GitHub Actions executa os testes em pull requests e pushes na main. Uma tag como `v1.0.0` também publica a imagem validada pelo fluxo em `ghcr.io/derickdutradev/truckyard:v1.0.0`. A implantação pública depende da escolha de hospedagem e armazenamento persistente.

## Viagens

Nos detalhes do caminhão no pátio, informe origem e destino para planejar uma viagem. Cada caminhão pode ter uma viagem aberta. A confirmação de saída mostra o destino e registra a partida. A próxima entrada conclui a viagem e libera o caminhão para outra. Cargas e notas adicionadas durante uma viagem aberta ficam vinculadas a ela. Registros anteriores continuam associados ao veículo.
