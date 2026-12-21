# Publicação do MidiaViewer

- A cada novo build do app Windows, publique o Release x64 autocontido em `dist\MidiaViewer\MidiaViewer.exe`, com todas as dependências. Use `./Build.ps1` na raiz deste projeto.
- Mantenha esse caminho fixo. Não crie pastas por versão. Se o executável estiver em uso, preserve a sessão do usuário e peça que feche o programa antes de atualizar.
- Ao distribuir o app Android, atualize `dist\MidiaViewer-Android.apk`.
