<h1 align="center">Reset AnyDesk</h1>

<p align="center">Aplicativo portátil para redefinir as configurações locais do AnyDesk no Windows.</p>

> Como o executável ainda não tem assinatura digital, ele não está disponível para download. Para gerá-lo, siga as instruções em [Compilar no Windows](#compilar-no-windows).

<p align="center">
  <a href="#como-usar">Como usar</a> ·
  <a href="#como-funciona">Como funciona</a> ·
  <a href="#desenvolvimento">Desenvolvimento</a>
</p>

<p align="center">
  <img src="assets/reset-anydesk-screenshot.svg" width="424" alt="Tela inicial do Reset AnyDesk 1.1.0 em inglês, com UK selecionado e os botões Cancel e Reset">
</p>

## Como usar

O aplicativo requer Windows com .NET Framework 4.5 ou superior.

Ao abrir, o aplicativo pré-seleciona **BR** (português do Brasil) se o idioma de exibição do Windows for português e **UK** (inglês britânico) nos demais casos. Você pode trocar o idioma no canto superior esquerdo antes de confirmar a redefinição. A escolha vale até fechar o aplicativo.

A janela ajusta o tamanho e a quebra de linhas à escala e à área útil do monitor. Mensagens longas têm rolagem.

> **Antes de usar**
>
> A redefinição apaga as configurações e o histórico local do AnyDesk. O código de identificação pode mudar quando você abrir o AnyDesk novamente.

1. Feche completamente o AnyDesk. Se o serviço do AnyDesk estiver ativo, pare-o no Gerenciador de Tarefas.
2. Abra `ResetAnyDesk.exe` e clique em **Redefinir**. Autorize a solicitação de administrador, se aparecer.
3. Quando aparecer o sinal verde de confirmação, feche a janela pelo **X** e abra o AnyDesk novamente.

## Como funciona

O aplicativo limpa o conteúdo de `%APPDATA%\AnyDesk` e `%ProgramData%\AnyDesk`, preservando as pastas principais. Pastas ausentes são ignoradas. Se algum arquivo ficar bloqueado ou inacessível, a janela informa que a redefinição foi incompleta.

## Desenvolvimento

O projeto usa C#, Windows Forms e .NET Framework.

### Código-fonte

- Inicialização, verificação do AnyDesk e comunicação com a instância elevada. [Program.cs](src/Program.cs) · [ElevationChannel.cs](src/ElevationChannel.cs)
- Validação dos caminhos, limpeza e registro das falhas. [ResetCleaner.cs](src/ResetCleaner.cs) · [ResetResult.cs](src/ResetResult.cs)
- Janela compartilhada pela versão principal e pela prévia, incluindo os botões e o progresso. [ResetForm.cs](src/ResetForm.cs) · [ResetTheme.cs](src/ResetTheme.cs)
- Traduções incorporadas ao executável. [I18n.cs](src/I18n.cs) · [Português](src/Strings.pt-BR.resx) · [Inglês](src/Strings.en-GB.resx)
- Reprodução da animação vetorial incorporada ao executável. [SuccessAnimation.cs](src/SuccessAnimation.cs)

### Compilar no Windows

Execute o comando abaixo na raiz do projeto. A compilação usa `app.manifest`, `assets/anydesk.ico` e `assets/Success.frames.gz`.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

A compilação gera `dist/ResetAnyDesk.exe` e `dist/SHA256.txt`.

### Prévia e testes

Gere a prévia e execute os testes com os comandos abaixo.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Preview
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

Abra `dist/preview/PreviewResetAnyDesk.exe` para simular o fluxo da interface com o AnyDesk aberto. Os testes usam arquivos isolados e salvam as capturas em `.test-output/`.

### Branches e releases

Abra pull requests de desenvolvimento para `develop`. O CI compila o projeto no Windows e executa os testes em cada pull request.

Para publicar uma versão, abra uma pull request de `develop` para `main`. Após o merge, crie a tag da versão em `main` e publique a release no GitHub.
