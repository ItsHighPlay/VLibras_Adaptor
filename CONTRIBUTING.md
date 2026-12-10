# Como Contribuir com o VLibras_Adaptor

Obrigado pelo interesse em melhorar o **VLibras_Adaptor** e ampliar o acesso gratuito e offline à Língua Brasileira de Sinais (Libras)!

---

## Como Testar uma Modificação em Menos de 1 Minuto

### 1. Se você alterou o Aplicativo Windows (`desktop_app/VLibrasAdaptor.cs` ou `studio_recorder.html`)
1. Clique duas vezes em `desktop_app\build_windows.bat` para recompilar o `VLibras_Adaptor.exe` (leva menos de 1 segundo, sem precisar instalar Visual Studio).
2. Teste abrindo o `VLibras_Adaptor.exe` normalmente **ou** rode o modo automatizado de teste no terminal:
   ```bat
   VLibras_Adaptor.exe --batch "caminho\para\teste.srt" "pasta_saida"
   ```

### 2. Se você alterou os Módulos Python ou Web Studio (`vlibras_adaptor.py`, `util/*.py`, `web_local/index.html`)
```bash
# Converter um .SRT via CLI para validar o pipeline:
.venv/bin/python vlibras_adaptor.py --srt teste.srt -o /tmp/teste_saida

# Iniciar o Web Studio Local:
.venv/bin/python vlibras_adaptor.py --serve --port 8765
```

---

## Diretrizes do Projeto

1. **Simplicidade para Quem Não Programa:** qualquer recurso novo deve continuar fácil de usar com 1 ou 2 cliques, sem exigir configuração manual de variáveis de ambiente.
2. **Performance-First (PCs Fracos):** mantenha o consumo de memória enxuto (evite bibliotecas gigantes desnecessárias; no C# mantenha compatibilidade com o compilador nativo `.NET Framework 4.8` que já vem no Windows 10/11).
3. **Acessibilidade Visual (ABNT NBR 15290):** preserve alto contraste entre o intérprete 3D e o fundo da Janela de Libras para que a configuração das mãos fique sempre nítida.
4. **Segurança (Zero Segredos):** nunca envie chaves de API privadas, tokens ou arquivos `.mp4`/`.webm` pesados de teste nos commits.

---

## Onde Encontrar Ajuda Técnica no Repositório

- Manual de uso leigo e solução de problemas: [`docs/GUIA_DO_USUARIO.md`](docs/GUIA_DO_USUARIO.md)
- Receitas de alteração do código, ponte 3D Unity WebGL e API REST: [`docs/GUIA_DE_MODIFICACAO.md`](docs/GUIA_DE_MODIFICACAO.md)
