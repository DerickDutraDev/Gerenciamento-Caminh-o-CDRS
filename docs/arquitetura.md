# Arquitetura do pátio

O TruckYard serve a interface React e a API ASP.NET Core na mesma aplicação. A tela exibe o último estado consultado. A API confere os dados novamente antes de gravar, porque outra pessoa pode ter alterado o veículo enquanto o formulário estava aberto.

## Caminho de uma operação

```mermaid
flowchart TD
    UI["React e TypeScript"] -->|HTTP| API["ASP.NET Core · sessão, permissões e validação"]
    API -->|Consulta de caminhões| Q["FleetQuery"]
    API -->|Cadastro e edição| T["TruckService"]
    API -->|Entrada ou saída| M["MovementService"]
    T -->|Mudança de situação| M
    T --> S["TruckState · veículo e viagem aberta"]
    M --> S
    M --> D["Regras de Truck, Trip e LoadLimit"]
    T --> D
    S --> EF["AppDbContext · EF Core"]
    Q --> EF
    T --> EF
    M --> EF
    EF --> DB[("SQLite")]
    API -.->|Operação bem-sucedida| H["SignalR"]
    H -.->|YardChanged| UI
```

- **Leitura.** [FleetQuery](../TruckYard/Data/FleetQuery.cs) reúne as consultas de caminhões. A consulta paginada lê os totais e os veículos na mesma transação para que correspondam ao mesmo instante.
- **Escrita.** [TruckService](../TruckYard/Services/TruckService.cs) cuida da placa, da capacidade e do vínculo com o motorista. Quando a edição muda a presença no pátio, [MovementService](../TruckYard/Services/MovementService.cs) aplica as mesmas verificações e os mesmos efeitos da portaria. A edição inteira usa uma única [transação](../TruckYard/Services/Operation.cs).
- **Concorrência.** Os [formulários](../frontend/src/yard/tasks.ts) enviam a versão, a situação, o motorista e a viagem que o operador viu ao editar ou movimentar o caminhão. [TruckState](../TruckYard/Services/TruckState.cs) compara os valores informados com o banco. Nos identificadores de motorista e viagem, zero indica ausência de vínculo. Omitir o campo dispensa essa comparação para clientes antigos.
- **Atualização das telas.** Após uma resposta de sucesso nas rotas monitoradas, [YardChanges](../TruckYard/Api/YardHub.cs) emite um aviso sem dados do veículo. A [interface](../frontend/src/live.ts) consulta a API novamente e adia a atualização enquanto há um diálogo aberto. Uma falha na notificação não desfaz a gravação.

## Saída e reenvio pela portaria

```mermaid
sequenceDiagram
    participant Tela as Formulário de saída
    participant API as API de movimentos
    participant Servico as MovementService
    participant Banco as SQLite
    Tela->>API: POST /api/movements/exit com operationId e estado esperado
    API->>Servico: Register
    Servico->>Banco: Abrir transação e buscar operationId
    alt Mesmo identificador e mesmos dados
        Servico-->>API: Movimento já gravado
        API-->>Tela: 200 com o identificador original
    else Mesmo identificador com dados diferentes
        Servico-->>API: Recusar reutilização
        API-->>Tela: 409 sem nova saída
    else Operação nova
        Servico->>Banco: Ler caminhão, motorista e viagem aberta
        Servico->>Servico: Conferir estado e condições da saída
        opt Estado e condições iniciais válidos
            Servico->>Banco: Consultar pesos das cargas ativas
        end
        alt Estado divergente ou saída bloqueada
            Servico->>Banco: Encerrar sem confirmar alterações
            API-->>Tela: 409 com a causa do conflito
        else Saída permitida
            Servico->>Banco: Persistir saída, estado, viagem se houver e auditoria
            Servico->>Banco: Confirmar transação
            API-->>Tela: 200 com o movimento
        end
    end
```

A busca por `operationId` vem antes da comparação da versão. Se o servidor registrou a saída e a rede caiu antes da resposta, a versão do caminhão já mudou. O [formulário de movimento](../frontend/src/yard/MovementForm.tsx) mantém o identificador durante as tentativas no mesmo diálogo. Ao reabrir o formulário, o operador deve conferir o histórico antes de repetir a operação.

O peso e a capacidade ficam registrados na saída. No retorno, a aplicação libera as cargas ativas e conclui a viagem aberta, quando houver. Uma chegada fora do prazo pode exigir justificativa. A API sinaliza essa condição com `delay_reason` e a tela exibe o campo correspondente.

## Como verificar uma alteração

| Comportamento | Teste de referência |
| --- | --- |
| Saída no limite de peso, retorno e bloqueio por CNH vencida nas duas rotas | [YardTransitionTests](../TruckYard/tests/TruckYard.Tests/YardTransitionTests.cs) |
| Reenvio de uma saída e alteração concorrente do cadastro | [ReliabilityTests](../TruckYard/tests/TruckYard.Tests/ReliabilityTests.cs) |
| Perda da resposta e solicitação de justificativa durante o retorno | [MovementForm.test.tsx](../frontend/src/yard/MovementForm.test.tsx) |
| Operação no navegador e recuperação dos dados em outra instância | [test_ui.py](../scripts/test_ui.py) |

Consulte os [comandos de teste e entrega](../README.md#testes-e-entrega) para reproduzir as verificações.
