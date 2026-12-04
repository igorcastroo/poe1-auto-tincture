# PoE1 Auto Tincture

![Ícone do TinctureHUD, uma garrafinha âmbar](TinctureHUD.png)

Automação para Windows que acompanha até duas tinctures na barra do **Path of Exile 1**. Enquanto você segura o botão de ataque, o aplicativo usa a tecla do slot quando detecta que a tincture está pronta.

## Funcionalidades

- Reconhece duas aparências de tincture nos cinco slots da barra e acompanha mudanças de posição.
- Permite escolher os slots manualmente para itens com outra aparência.
- Lê as teclas dos slots na configuração do PoE e envia um comando por vez, com um intervalo entre eles.
- Identifica tinctures ativas ou em recarga pela borda e pela faixa abaixo do slot.
- Pode salvar logs e recortes da barra para diagnóstico.

## Como usar

1. Abra o aplicativo e escolha **W**, **botão direito do mouse** ou **W ou botão direito**.
2. Marque **Encontrar as tinctures na barra** para usar o reconhecimento automático. Marque **Usar também a tincture B** se for usar duas.
3. Clique em **Iniciar**, volte ao PoE e segure o botão de ataque. Pressione **F8** para pausar.

O aplicativo atua com o PoE em primeiro plano. Por exemplo, se uma tincture reconhecida passar para o slot 4 e esse slot estiver associado a **E**, o aplicativo passa a usar **E**. Se você alterar as teclas no jogo, pause e clique em **Iniciar** outra vez para recarregar o `production_Config.ini`.

## Diagnóstico

Marque **Gravar log e prints** antes de iniciar para registrar o estado detectado em cada slot, a tecla enviada e a confirmação visual da ativação. **Abrir diagnóstico** mostra o `eventos.txt` e os recortes da barra salvos na sessão.

## Estrutura do código

O projeto usa **C#**, **Windows Forms**, **.NET Framework** e APIs **Win32**.

| Arquivo | Responsabilidade |
| --- | --- |
| [Tincture.cs](Tincture.cs) | Interface, preferências, teclas, controle de estado e acionamento. |
| [DetectorHud.cs](DetectorHud.cs) | Localização da barra, reconhecimento de itens e leitura dos estados do HUD. |
| [BeltLog.cs](BeltLog.cs) | Registro de eventos e gravação de recortes em sessões de diagnóstico. |

A compilação do detector precisa de duas imagens de referência locais, `belt.png` e `items.png`. Elas são incorporadas ao executável.

## Download

O executável para Windows será disponibilizado como anexo na página **Releases** do repositório.
