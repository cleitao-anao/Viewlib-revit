# ViewLIB

**ViewLIB** é um explorador e visualizador de componentes CAD 3D elegante, rápido e moderno. Criado nativamente em WPF (.NET 8), ele tem foco em organizar, visualizar e interagir com bibliotecas de componentes (como arquivos Revit, OBJ, STL, etc.) sem precisar abrir o software de modelagem pesado.

---

## 🚀 Recursos Principais

- **Visualizador 3D Integrado:** Renderização 3D de alta performance utilizando o HelixToolkit (DirectX 11). Navegue, rotacione e dê zoom em modelos `.glb`, `.gltf`, `.obj`, `.rvt` e `.rfa` diretamente na interface.
- **Leitura Nativa de Arquivos Revit (OLE/CFB):** Extrai instantaneamente miniaturas embutidas (`RevitPreview4.0`), versão/build do Revit (`BasicFileInfo`) e categorias/tipos de famílias (`PartAtom`) sem precisar do Autodesk Revit instalado.
- **Conversão 3D Offline e Sob Demanda:**
  - Conversão offline de projetos `.rvt` para `.glb` via `rvt-gltf.exe`.
  - Conversão sob demanda ou em lote usando o Add-in integrado (`ViewLIB.RevitAddin`) quando o Revit está instalado.
- **Gerenciador de Arquivos Completo:** Explore pastas locais com carregamento *lazy*, crie pastas, renomeie, exclua e mova arquivos via *Drag & Drop* preservando automaticamente todo o cache de miniaturas, tags, favoritos e modelos 3D.
- **Metadados e Organização:**
  - Sistema de **Favoritos (⭐)** para encontrar arquivos rapidamente.
  - Sistema de **Tags (🏷️)** com sugestões automáticas baseadas na categoria e versão do Revit.
- **Gerenciamento de Temas Dinâmico:** Suporte nativo a Temas (Padrão do Sistema, Cinza Escuro, Claro e Verde Clássico), acompanhando automaticamente o modo Claro/Escuro do Windows.
- **Atualizador Automático & Instalador:** Verificação automática de novas versões via GitHub Releases e instalador Inno Setup que registra o Add-in do Revit automaticamente.

---

## 👥 Para Usuários

### Requisitos Mínimos
- **Sistema Operacional:** Windows 10 ou Windows 11.
- **Dependência:** [.NET 8.0 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0) instalado no PC.

### Como Usar
1. **Abrir Biblioteca:** Clique em `Abrir Pasta` e selecione a pasta onde seus componentes estão salvos (ex: sua biblioteca de famílias do Revit). O aplicativo lembrará a última pasta aberta automaticamente na próxima inicialização.
2. **Visualizar:** Clique em um item na barra lateral esquerda. Se for um arquivo 3D suportado, ele será renderizado imediatamente no painel direito.
3. **Navegação 3D:**
   - **Botão Direito do Mouse:** Rotacionar (Orbit).
   - **Botão do Meio / Scroll Clicado:** Mover (Pan).
   - **Roda do Mouse (Scroll):** Zoom In / Zoom Out.
   - **Botão ⟲ Centralizar:** No canto inferior esquerdo, enquadra o objeto perfeitamente na tela.
4. **Customização:** Altere a aparência clicando no botão `Temas` no canto superior direito.

---

## 💻 Para Desenvolvedores

### Tecnologias Utilizadas
- **Framework:** WPF (Windows Presentation Foundation) com .NET 8.0.
- **Padrão de Arquitetura:** MVVM (Model-View-ViewModel) usando `CommunityToolkit.Mvvm`.
- **Motor 3D:** `HelixToolkit.Wpf.SharpDX` para renderização acelerada por hardware (DirectX 11).
- **Formatos XAML:** Estilização puramente nativa, com separação responsiva de ResourceDictionaries.

### Estrutura da Solução

```text
Viewlib-revit/
├── ViewLIB/                  # Aplicação Desktop WPF (.NET 8)
│   ├── Converters/           # Conversores de binding XAML
│   ├── Models/               # Classes de domínio (FileItem, FolderItem, ConversionStatus)
│   ├── Services/             # Serviços isolados (OLE Metadata, ModelLoader, Tags, Favoritos, Update, etc.)
│   ├── Themes/               # ResourceDictionaries (Dark, Light, Green)
│   ├── ViewModels/           # Lógica de apresentação MVVM (MainViewModel)
│   └── Views/                # Janelas secundárias (OnboardingWindow, UpdateWindow)
├── ViewLIB.RevitAddin/       # Add-in do Autodesk Revit para exportação GLB em lote e sob demanda
├── ViewLIB.Tests/            # Suíte de testes automatizados (xUnit)
└── Installer/                # Script Inno Setup (ViewLIB.iss) e automação de build
```

### Como Compilar e Testar
1. Clone o repositório.
2. Certifique-se de ter o **.NET 8.0 SDK** instalado no Windows.
3. Restaure os pacotes, compile e execute os testes:
   ```bash
   dotnet restore ViewLIB.sln
   dotnet test ViewLIB.sln
   ```
4. Execute a aplicação:
   ```bash
   dotnet run --project ViewLIB/ViewLIB.csproj
   ```

---

**Desenvolvido com foco na melhor experiência de uso (UX) e organização de bibliotecas CAD.**
