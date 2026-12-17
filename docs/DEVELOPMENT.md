# Desenvolvimento

## Requisitos

- Windows 11.
- Visual Studio com desenvolvimento para Windows e MSBuild.
- .NET 8 SDK.
- Windows App SDK.

## Compilação

```powershell
dotnet build Ludryn.slnx -p:Platform=x64
```

## Gerar um instalador

Atualize a versão em `Ludryn/Package.appxmanifest` e execute:

```powershell
.\Build-LudrynRelease.ps1
```

Os arquivos finais serão criados em:

```text
artifacts\Release\
```

## Publicar uma versão

1. Atualize `CHANGELOG.md`.
2. Atualize a versão no manifesto.
3. Faça commit das alterações.
4. Crie uma tag com a mesma versão, por exemplo `v1.0.3.0`.
5. Envie a tag ao GitHub.

O workflow valida a versão, compila o instalador e cria a GitHub Release.

## Atualizador

O app consulta `https://api.github.com/repos/Sllinter/Ludryn/releases/latest`.
Publique uma release estável marcada como mais recente, com a tag `vA.B.C.D`
e o arquivo `Ludryn-Setup-A.B.C.D.exe` gerado pelo workflow. O app compara
os quatro números com a versão do MSIX e confere o tamanho e o campo
`digest` SHA-256 do GitHub antes de iniciar o instalador com `--update`.
Um commit ou uma tag sem release não dispara o aviso.

O modo de atualização usa `Add-AppxPackage` para atualizar o pacote existente.
Se o Windows recusar a atualização, o instalador não tenta remover o app.
A instalação inicial continua usando o fluxo normal do Setup.

Execute os testes do atualizador com o SDK do .NET 8 em qualquer plataforma.

```powershell
dotnet test Tests/Ludryn.Updates.Tests
```

Para testar de ponta a ponta no Windows 11, instale em uma máquina de teste
uma compilação com o atualizador e versão inferior à release que também
aceite `--update`. Confira o aviso, cancele a primeira solicitação de
administrador e tente novamente. Após a reabertura, verifique a versão,
os perfis e a biblioteca. Uma nova busca deve indicar que o app está atualizado.

## Dados locais

Chaves, caches, logs, certificados e pacotes gerados não devem ser enviados
ao Git. Consulte `.gitignore` antes de publicar alterações.
