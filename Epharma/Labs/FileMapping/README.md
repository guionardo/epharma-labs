# FileMapping

Converte arquivos de clientes (CSV ou largura fixa) para um arquivo CSV padrão.
O layout de cada cliente e o mapeamento dos campos são **dados**, salvos em JSON, não código.
Namespace: `Epharma.Labs.FileMapping`. Compatível com AOT.

> Estado: modelo, JSON, validação de templates e leitura dos arquivos. A conversão para o padrão vem na próxima entrega.

## Conceitos

| Tipo | O que descreve |
|---|---|
| `TargetSchema` | O arquivo padrão: campos, tipos e regras de validação (`required`, `maxLength`, `pattern`, `allowedValues`, `min`/`max`). |
| `ClientTemplate` | O arquivo de um cliente, numa versão de layout. Aponta para uma versão exata do `TargetSchema`. |
| `SourceLayout` | Formato (CSV ou largura fixa), encoding e onde está o código do tipo de registro (`recordType`). |
| `SourceRecord` | Um tipo de registro: código, papel (`Header`, `Detail`, `Trailer`), campos e mapeamentos. |
| `SourceField` | Onde ler um campo. Largura fixa usa `start` + `length`; CSV usa `column` (índice) ou `header` (nome da coluna). |
| `FieldMapping` | Campo do padrão ← campo do cliente (`source`) ou valor fixo (`constant`), com `transforms`, `valueMap`, `default`, `format`, `culture` e `decimals` implícitos. |

O mapeamento é sempre explícito: os nomes dos campos do cliente não precisam coincidir com os do padrão.

## Tipos de registro

Um arquivo pode misturar vários tipos de registro. O código do tipo fica numa posição (largura fixa) ou numa coluna (CSV):

- **Header**: no máximo um. Seus campos podem ir para cada linha de detalhe (`fromRecord`).
- **Detail**: zero ou mais linhas de cada tipo. Cada tipo de detalhe com mapeamentos gera linhas no padrão. Um tipo sem mapeamentos é reconhecido e ignorado.
- **Trailer**: no máximo um. Pode trazer o total de linhas (`recordCountField`), conferido na conversão.

O código só tem sentido dentro do template: o mesmo `02` pode ser médico num layout e endereço em outro.
Um arquivo com um só tipo de registro não define `recordType` e tem um único registro de detalhe.

## Leitura

`SourceReader.Read` lê o arquivo do cliente linha a linha e devolve cada linha (`SourceRow`) com o tipo de registro, o número da linha e o **texto puro** de cada campo. O leitor não converte nem valida valores; isso é a conversão.

```csharp
using var stream = File.OpenRead(path);
foreach (var row in SourceReader.Read(stream, template.Source))
    Console.WriteLine($"{row.LineNumber}: {row.Record.Name}");
```

- Ignora linhas em branco, que também não entram no total do trailer. Aceita CRLF e LF, e última linha sem quebra.
- Largura fixa: campo além do fim da linha vira texto vazio (ou parcial), como o `SUBSTR` do legado.
- CSV: aspas, aspas duplicadas e quebra de linha dentro de aspas (RFC 4180). Aspa no meio do valor é texto. O código do tipo de registro é comparado sem os espaços em volta.
- **Problema estrutural para a leitura** com `SourceFileException` (`Error`, `LineNumber`): tipo desconhecido, header fora da primeira linha, linha depois do trailer, trailer ausente, total do trailer errado, coluna não encontrada, aspa não fechada. A mensagem não traz valores do arquivo.
- Alguns problemas só aparecem no fim do arquivo, depois de o leitor já ter devolvido as linhas anteriores. Não grave o resultado da conversão antes de a leitura terminar.

## Arquivos reais

A pasta `Epharma/Labs/samples/` (fora do git, por ter dados pessoais) pode ter arquivos reais e templates em `samples/templates/layout-<versão>.json`. Os testes de `SampleFilesTests` leem esses arquivos quando a pasta existe e aparecem como ignorados quando ela não existe. As mensagens de falha desses testes nunca mostram valores dos campos.

## Exemplo de template (dados fictícios)

```json
{
  "id": "cliente-a",
  "version": 1,
  "targetSchemaId": "padrao",
  "targetSchemaVersion": 1,
  "source": {
    "format": "FixedWidth",
    "encoding": "windows-1252",
    "recordType": { "start": 0, "length": 2 },
    "records": [
      {
        "code": "00", "name": "header", "role": "Header",
        "fields": [ { "name": "NR_CLIENTE", "start": 2, "length": 6 } ]
      },
      {
        "code": "01", "name": "beneficiario",
        "fields": [
          { "name": "TP_MANUT", "start": 2, "length": 1 },
          { "name": "NR_DOC",   "start": 3, "length": 11 }
        ],
        "mappings": [
          { "target": "acao", "source": "TP_MANUT", "valueMap": { "I": "INCLUSAO", "A": "ATUALIZACAO" } },
          { "target": "documento", "source": "NR_DOC", "transforms": ["OnlyDigits"] },
          { "target": "cliente", "source": "NR_CLIENTE", "fromRecord": "00" }
        ]
      },
      {
        "code": "06", "name": "demissao",
        "fields": [ { "name": "NR_DOC", "start": 2, "length": 11 } ],
        "mappings": [
          { "target": "acao", "constant": "DEMISSAO" },
          { "target": "documento", "source": "NR_DOC" }
        ]
      },
      {
        "code": "99", "name": "trailer", "role": "Trailer",
        "fields": [ { "name": "QT_REGISTROS", "start": 2, "length": 6 } ],
        "recordCountField": "QT_REGISTROS"
      }
    ]
  }
}
```

## Uso

```csharp
var schema = FileMappingJson.ReadSchema(schemaJson);
var template = FileMappingJson.ReadTemplate(templateJson);

var issues = TemplateValidator.ValidateSchema(schema)
    .Concat(TemplateValidator.ValidateTemplate(template, schema))
    .ToList();

foreach (var issue in issues)
    Console.WriteLine(issue); // ex.: "source.records[1].mappings[2].source: The record has no field 'VL_TOT'."
```

## Validação do template

`TemplateValidator` devolve **todos** os problemas de uma vez, cada um com o caminho no JSON. Lista vazia = válido.

- O template aponta para o `id` e a `version` exatos do schema.
- Tipos de registro: código obrigatório, único e com o tamanho de `recordType.length`; no máximo um header e um trailer; mapeamentos só em detalhes; pelo menos um detalhe com mapeamentos.
- Campos: nomes únicos dentro do registro (sem diferenciar maiúsculas de minúsculas). Largura fixa: `start`/`length` obrigatórios e sem sobreposição. CSV: `column` **ou** `header`; `header` só com `hasHeader: true` e um único tipo de registro.
- Mapeamento: destino existe e é mapeado uma vez por registro; `source` **ou** `constant`; `source` existe no registro (ou no header, com `fromRecord`); `default` e `valueMap` só com `source`; `decimals` só para destino `Decimal`; `format` só para destino de data.
- Todo campo `required` do padrão tem mapeamento **em cada tipo de detalhe** que gera linhas.
- `recordCountField` só no trailer e apontando para um campo dele.
- Encoding, cultura e regex válidos.

## Decisões

- **Leitura estrita do JSON**: chave desconhecida, chave duplicada ou `null` em campo obrigatório lançam `JsonException`. Uma chave digitada errado (`"sorce"`) não pode virar um mapeamento vazio em silêncio.
- **Propriedades opcionais com `set`, não `init`**: com `init`, o source generator do System.Text.Json sobrescreve os valores padrão com `default(T)` quando a chave falta no JSON.
- **Template preso a uma versão do schema**: um template feito para outra versão pode apontar para campos que mudaram de tipo ou sumiram.
- **Código de tipo repetido é erro**: o segundo registro com o mesmo código nunca seria usado.
- **Validação estrutural separada da conversão**: o leitor de JSON só confere o formato; as regras ficam no `TemplateValidator`. O valor de `constant`, `default` e `valueMap` contra o tipo do destino é conferido na conversão.
- **Fora da biblioteca**: consultas a banco (ex.: "o benefício existe?") ficam com quem usa a biblioteca, por um validador customizado na etapa de conversão.

## Testes

```bash
dotnet test Epharma/Labs/Tests --filter "FullyQualifiedName~FileMapping|FullyQualifiedName~TemplateValidator|FullyQualifiedName~SourceReader|FullyQualifiedName~SampleFiles"
```
