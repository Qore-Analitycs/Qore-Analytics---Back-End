# Banco de Dados — Qore Analytics (PostgreSQL)

## Script principal
* [qore_analytics.sql](./qore_analytics.sql) — Schema completo e idempotente para PostgreSQL 15+ (ENUMs, tabelas, triggers, índices e dados iniciais com senhas em SHA-256 compatíveis com o Back-End).

## Como rodar no pgAdmin
1. Crie um database vazio (ex.: `qore-analitycs`).
2. Abra a **Query Tool** nesse database.
3. Abra e execute o arquivo `database/qore_analytics.sql` completo (**F5**).

## Credenciais iniciais (seed)
| Usuário | E-mail | Senha | Perfil |
| :--- | :--- | :--- | :--- |
| Luis | `luis@email.com` | `123456` | `ADMIN` |
| Carlos Henrique | `carlos.henrique@email.com` | `Carlos@123456` | `DEV` |
| Guliguli | `gu@email.com` | `123456` | `ADMIN` |
| João Silva | `joao.silva@email.com` | `Senha@123` | `ADMIN` |
