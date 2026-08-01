# Prompt do Projeto: Visualizador Desktop de Componentes CAD (DWG/RVT/RFA)

## Contexto
Preciso construir um aplicativo desktop em **C# / .NET / WPF** para uma arquiteta visualizar uma biblioteca pessoal de componentes de arquitetura e interiores (modelos de móveis de cozinha, plantas baixas, elementos diversos), originados de arquivos **.dwg**, **.rvt** e **.rfa**. Os arquivos ficam armazenados localmente no PC ou em uma pasta sincronizada do Google Drive.

## Requisitos principais
- **Plataforma**: Windows desktop (não web, não mobile).
- **Leve e rápido**: baixo uso de memória e inicialização rápida; não pode se comportar como um app pesado tipo Electron.
- **Dois modos de visualização**:
  1. **Modo 3D**: navegação interativa (orbitar, zoom, pan) do modelo carregado.
  2. **Modo Foto**: exibição de uma imagem renderizada (thumbnail estático) do componente, sem precisar carregar a cena 3D interativa.
- **Custo**: solução gratuita ou de baixo custo — evitar SDKs comerciais caros (ex: licenças ODA/Autodesk pagas).
- **Origem dos arquivos**: DWG, RVT, RFA não são lidos diretamente pelo app (são formatos proprietários fechados). O fluxo passa por uma etapa de **conversão/exportação prévia** para formatos abertos.

## Arquitetura proposta

### 1. Pipeline de conversão (etapa prévia, roda uma vez por arquivo)
- **RVT/RFA → glTF/GLB**: um add-in em C# para o Revit (usando a Revit API, que a arquiteta já tem acesso via sua licença) exporta os modelos para glTF.
- **DWG → DXF → geometria**: usar o **ODA File Converter** (gratuito) para converter DWG em DXF, depois processar localmente.
- Arquivos convertidos ficam cacheados em uma pasta local (ex: `~/BibliotecaConvertida/`) para não precisar reconverter toda vez.
- Nessa mesma etapa, gerar automaticamente uma imagem renderizada (PNG) de cada componente em ângulos padrão, para alimentar o "Modo Foto".

### 2. Visualizador desktop (aplicativo principal)
- **UI**: WPF (nativo do Windows, sem dependências pesadas).
- **Engine 3D**: HelixToolkit (`HelixToolkit.Wpf.SharpDX`, baseado em DirectX11) — biblioteca open-source (MIT) voltada para CAD/engenharia, não para jogos.
- **Parsers**:
  - `SharpGLTF` para ler arquivos glTF/GLB exportados do Revit e converter em `MeshGeometry3D`.
  - `netDxf` para ler entidades de arquivos DXF convertidos a partir de DWG.
- **Modo Foto**: usa a mesma cena WPF, mas renderiza para bitmap offscreen (`RenderTargetBitmap` / `Viewport3DX.RenderBitmap()`) em vez de exibir interativamente; resultado cacheado como PNG.
- **Catálogo/navegação**: interface tipo galeria/árvore de pastas para navegar entre componentes, com miniaturas (PNG) e opção de abrir em 3D interativo.

### 3. Otimizações de performance
- Carregamento sob demanda (lazy loading): só instancia geometria 3D quando o componente é aberto.
- Instancing de geometria repetida (`InstancingMeshGeometryModel3D`) para componentes duplicados (ex: mesmo armário repetido numa planta).
- Liberação de memória (Dispose de buffers GPU) ao trocar de item no catálogo.

## Entregáveis esperados (fases)
1. Visualizador standalone: abre glTF/OBJ, alterna modo 3D / modo foto, navegação em pastas.
2. Add-in Revit para exportação em lote (RVT/RFA → glTF).
3. Pipeline DWG → DXF → geometria utilizável no viewport.
4. Geração automática de thumbnails na conversão.
5. Catálogo/biblioteca com busca, tags e favoritos.

## Restrições e observações importantes
- Não existe biblioteca gratuita para ler RVT/RFA diretamente; a conversão depende do Revit (via add-in) ou de serviços pagos (Autodesk Platform Services/ODA SDK), que estão fora do orçamento definido.
- DXF exportado de DWG pode perder informações de sólidos 3D complexos — validar com arquivos reais antes de fechar o pipeline.
- A exportação para glTF pode simplificar parâmetros/materiais do Revit; isso é aceitável pois o objetivo é apenas visualização, não edição.

## O que peço
Ajude a estruturar/implementar este projeto em C#/.NET, começando por [ex: a solução WPF com HelixToolkit configurado / o parser SharpGLTF / o add-in Revit de exportação — especificar conforme a etapa desejada].
