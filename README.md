# QuiosqueBI - Backend API

![C#](https://img.shields.io/badge/c%23-%23239120.svg?style=for-the-badge&logo=c-sharp&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![Postgres](https://img.shields.io/badge/postgres-%23316192.svg?style=for-the-badge&logo=postgresql&logoColor=white)

Este repositório contém o backend da aplicação **QuiosqueBI**, uma plataforma de análise de dados inteligente. A API foi construída com **.NET 8 (C#)** e é responsável por toda a lógica de negócio, incluindo autenticação de usuários, processamento local de planilhas, integração com IA (apenas metadados) e persistência de dados.

---

> ### Frontend Interativo
> A interface desta aplicação foi construída com Vue.js 3 e está em um repositório separado.
> **[Acesse o repositório do Frontend aqui](https://github.com/jv-dias/QuiosqueBI)**

---

## Arquitetura e Conceito

O backend segue uma arquitetura em camadas com serviço orquestrador (`AnaliseOrquestradorService`) para separação de responsabilidades e manutenibilidade:

1. **Autenticação:** Valida usuários com **ASP.NET Core Identity** e emite **Tokens JWT** para autorizar requisições.
2. **Coleta e Preparação:** Lê arquivos `.csv` (delimitadores `,` e `;`) e `.xlsx` em memória, normaliza cabeçalhos e sanitiza valores numéricos e monetários (`R$`).
3. **Profiling Semântico e Privacidade:** Aplica amostragem estatística para inferir tipos semânticos e mascara exemplos sensíveis (`[Anonimizado LGPD]`) antes de qualquer chamada externa.
4. **Planejamento com IA e Cálculo Local:** Envia apenas metadados e o objetivo textual ao **Google Gemini**, valida estritamente as métricas sugeridas e executa as agregações localmente via **PLINQ**, com ordenação cronológica (diária ou mensal) e consolidação **Top-7 + "Outros"** para categorias.
5. **Persistência:** Armazena os resultados consolidados em formato `jsonb` no **PostgreSQL**, vinculados ao usuário autenticado.

## Stack de Tecnologias

* **Framework:** .NET 8, ASP.NET Core
* **Linguagem:** C#
* **Banco de Dados:** PostgreSQL
* **ORM:** Entity Framework Core
* **Autenticação:** ASP.NET Core Identity, JWT (JSON Web Tokens)
* **Inteligência Artificial:** Google Gemini API
* **Testes:** xUnit, Moq, AwesomeAssertions

## Como Rodar Localmente

### Pré-requisitos
* [.NET 8 SDK](https://dotnet.microsoft.com/download)
* [PostgreSQL](https://www.postgresql.org/download/) instalado e em execução localmente (porta padrão `5432`)

### Passos

1. **Clone o repositório:**
   ```sh
   git clone https://github.com/jv-dias/QuiosqueBI-Backend.git
   cd QuiosqueBI-Backend
   ```

2. **Configure o ambiente de desenvolvimento:**
   Na pasta `QuiosqueBI.API`, crie um arquivo `appsettings.Development.json` (já ignorado pelo Git):

   ```json
   {
     "ConnectionStrings": {
       "DefaultConnection": "Server=localhost;Port=5432;Database=QuiosqueBI_DB;User Id=postgres;Password=sua_senha_aqui;"
     },
     "Gemini": {
       "ApiKey": "SUA_CHAVE_API_DO_GEMINI"
     },
     "Jwt": {
       "SecretKey": "SUA_CHAVE_SECRETA_COM_NO_MINIMO_32_CARACTERES",
       "Issuer": "http://localhost:5159",
       "Audience": "http://localhost:5159"
     }
   }
   ```

3. **Execute a API:**
   ```sh
   dotnet run --project QuiosqueBI.API/QuiosqueBI.API.csproj --launch-profile http
   ```
   As migrações do Entity Framework Core e as roles iniciais são aplicadas automaticamente na inicialização. A API ficará acessível em `http://localhost:5159`.

4. **Execute os testes unitários:**
   ```sh
   dotnet test QuiosqueBI-Backend.sln
   ```

## Destaques da Arquitetura

* **Privacidade por Design:** Dados brutos das planilhas nunca saem do servidor local; apenas metadados semânticos e exemplos anonimizados são enviados ao Google Gemini.
* **Segurança:** Autenticação JWT, política de senhas alinhada ao frontend, validação de extensão/tamanho no upload (`.csv`/`.xlsx`, até 20 MB), CORS configurável e DTOs imutáveis na API.
* **Processamento Determinístico Local:** Agregações em memória via PLINQ com tratamento temporal automático e redução de ruído visual (Top-7 + "Outros").

## Licença

Este projeto está sob a licença MIT. Veja o arquivo [LICENSE](LICENSE.md) para mais detalhes.
