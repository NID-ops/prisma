# Prisma

Finanças pessoais no computador e no celular: gastos do mês, investimentos, metas e viagens. Seus lançamentos ficam no seu PC e também saem em uma planilha. Se você quiser, o botão **Nuvem** guarda uma cópia criptografada com a sua senha em um repositório privado seu, para usar no PC e no celular.

## Instalar

1. Baixe o arquivo [Instalar-Prisma.exe](Instalar-Prisma.exe) (Windows 10 ou 11, 64 bits).
2. Abra e clique em **OK**.

O programa não tem assinatura paga, então o Windows pode mostrar um aviso na primeira vez.

## No celular (Android)
1. No celular, abra a [versão mais nova](https://github.com/NID-ops/prisma/releases/latest) e baixe o **Prisma.apk**.
2. Toque no arquivo. Se o Android pedir, permita instalar por esse navegador.
3. Abra o Prisma e conecte a nuvem com o mesmo repositório, a mesma chave e a mesma senha do PC.

## Atualizar

O Prisma avisa quando sai uma versão nova. Clique em **Atualizar agora**: no PC, ele fecha e abre de novo sozinho; no celular, ele baixa o arquivo e você toca nele. A atualização não mexe nos seus lançamentos.

## Pastas

- `versao.json`: a versão mais nova, que o programa lê para saber se precisa atualizar.
- `pacotes`: os arquivos de cada versão.
- `codigo`: o código do programa. `programa/montar.ps1` monta o Prisma no PC, e `celular` é o app de Android, montado pelo próprio GitHub.

A exibição das telas usa o Microsoft WebView2, com a licença em `codigo/programa/webview2/LICENSE.txt`.
