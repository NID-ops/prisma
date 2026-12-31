# Prisma

Finanças pessoais no computador: gastos do mês, investimentos, metas e viagens. Seus lançamentos ficam no seu PC e também saem em uma planilha. Se você quiser, o botão **Nuvem** guarda uma cópia criptografada com a sua senha em um repositório privado seu, para usar em mais de um computador.

## Instalar

1. Baixe o arquivo [Instalar-Prisma.exe](Instalar-Prisma.exe) (Windows 10 ou 11, 64 bits).
2. Abra e clique em **OK**.

O programa não tem assinatura paga, então o Windows pode mostrar um aviso na primeira vez.

## Atualizar

O Prisma avisa quando sai uma versão nova. Clique em **Atualizar agora**: ele fecha e abre de novo sozinho. A atualização não mexe nos seus lançamentos.

## Pastas

- `versao.json`: a versão mais nova, que o programa lê para saber se precisa atualizar.
- `pacotes`: os arquivos de cada versão.
- `codigo`: o código do programa. `programa/montar.ps1` monta o Prisma.

A exibição das telas usa o Microsoft WebView2, com a licença em `codigo/programa/webview2/LICENSE.txt`.
