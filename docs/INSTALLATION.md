# Instalação do Ludryn

## Pré-requisitos

- Windows 11 atualizado.
- Computador compatível com o Xbox Full Screen Experience.
- Uma conta de administrador para concluir a instalação.

## 1. Habilite o Xbox Full Screen Experience

Baixe a versão mais recente do
[Xbox Full Screen Experience Tool](https://github.com/8bit2qubit/XboxFullScreenExperienceTool),
execute a ferramenta e reinicie o Windows caso seja solicitado.

## 2. Instale o Ludryn

1. Baixe [Ludryn-Setup.exe](../../releases/latest/download/Ludryn-Setup.exe).
2. Execute o arquivo.
3. Confirme a solicitação de administrador.
4. Quando perguntado, confirme que o FSE já foi habilitado.
5. Aguarde a mensagem **Ludryn instalado**.

O Setup instala automaticamente:

- O pacote MSIX do Ludryn.
- O Windows App Runtime necessário.
- O certificado usado para validar o pacote.
- A integração que permite selecionar o Ludryn como Xbox Home App.

## 3. Selecione o Ludryn como Home App

Abra no Windows:

```text
Configurações > Jogos > Experiência de tela inteira
```

Selecione **Ludryn** como aplicativo inicial.

## 4. Configure as artes

No Ludryn, abra `Configurações > SteamGridDB`, crie uma chave no site oficial
e cole-a no aplicativo. Sem uma chave, os jogos continuam funcionando, mas
podem aparecer sem as artes online.

## Atualizações

Se você usa a versão 1.0.9.0 ou anterior, instale uma vez o
[Ludryn-Setup.exe](../../releases/latest/download/Ludryn-Setup.exe) da versão
1.0.10.0 ou posterior para receber o atualizador.

O Ludryn consulta a última versão estável no GitHub ao abrir e a cada seis
horas. Quando há uma nova versão, aparece um ponto na aba **Configurações**.

1. Abra **Configurações → Sobre o app**. Para verificar na hora, selecione **Buscar atualizações**.
2. Se houver uma nova versão, selecione **Atualizar** e aguarde o download e a verificação do arquivo.
3. Confirme a solicitação de administrador do Windows na conta em que o Ludryn está instalado.
4. O Windows fecha o Ludryn durante a atualização. O instalador tenta reabri-lo em seguida. Confira a versão em **Sobre o app**.

A atualização mantém o pacote instalado e preserva os dados do usuário.
Se cancelar a autorização, você pode tentar novamente na mesma página.
Se a verificação falhar, busque atualizações novamente antes de tentar instalar.

## Solução de problemas

Ao relatar um problema, informe:

- A versão do Windows.
- A versão do Ludryn.
- O que estava sendo feito antes do erro.
- Os arquivos da pasta `Logs` do Ludryn, quando existirem.

Use a [página de issues](../../issues/new/choose) para enviar o relato.
