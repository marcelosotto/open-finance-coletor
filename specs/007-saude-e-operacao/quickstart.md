# Quickstart: Saúde e operação

1. Suba o ambiente local: `docker compose up -d` e o Coletor com o papel `coleta` (veja o README).
2. Veja a saúde:

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- saude
```

   Com o Simulator respondendo, o semáforo fica `verde` com "Tudo em dia" e a instância aparece ativa.
3. Pare o Simulator por alguns minutos: as coletas falham, a taxa de erro sobe e a linha da transmissora fica `amarelo`.
4. Pare o Coletor com Ctrl+C e rode `saude` de novo: a instância aparece parada, e o semáforo fica `vermelho` com "Nenhuma instância de coleta ativa".
5. Veja a série e os alertas:

```powershell
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- saude series --de 2026-11-25T08:00:00Z --ate 2026-11-25T09:00:00Z
dotnet run --project tools/OpenFinance.Coletor.Ferramentas -- saude alertas --estado aberto
```
