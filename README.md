# PoE1 Auto Tincture

![Ícone do TinctureHUD, uma garrafinha âmbar](TinctureHUD.png)

Automação para Windows que acompanha até duas tinctures na barra do **Path of Exile 1**. Enquanto você segura o botão de ataque, o aplicativo usa a tecla do slot quando detecta que a tincture está pronta.

## Funcionalidades

- Reconhece duas aparências de tincture nos cinco slots da barra e acompanha mudanças de posição.
- Lê as teclas dos slots na configuração do PoE e envia um comando por vez, com um intervalo entre eles.
- Identifica tinctures ativas ou em recarga pela borda e pela faixa abaixo do slot.
- Pode salvar logs e recortes da barra para diagnóstico.

## Como usar

1. Abra o aplicativo. O monitoramento começa automaticamente com as preferências salvas.
2. Volte ao PoE e segure o botão de ataque configurado. A janela mostra os slots detectados para cada tincture.
3. Para alterar o botão de ataque ou habilitar a segunda tincture, pressione **F8** ou clique em **Pausar**. Ajuste as opções e clique em **Iniciar** para retomar.

O intervalo entre teclas é sorteado entre os dois valores configurados na tela (padrão de 0 a 1000 ms). Use valores iguais para um intervalo fixo. Quando um item some temporariamente da leitura, o indicador mostra o último slot confirmado.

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

A compilação do detector precisa de duas imagens de referência locais, `belt.png` e `items.png`. Elas são incorporadas ao executável. Para incluir a referência adicional para os modos Janela e Janela em tela cheia, passe também `/resource:assets\display-items.png,display-items.png` ao compilador.

## Testes

Na raiz do projeto, execute no PowerShell do Windows com o .NET Framework 4.x instalado:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\run.ps1
```

A suíte compila o código-fonte atual e usa imagens sintéticas para verificar a localização da barra, o reconhecimento das tinctures e as transições entre ativação e recarga. Ela roda sem abrir o PoE ou enviar teclas e retorna código de saída 1 se um teste falhar.

## Download

Baixe **TinctureHUD.exe** na [release mais recente para Windows](https://github.com/igorcastroo/poe1-auto-tincture/releases/latest).
