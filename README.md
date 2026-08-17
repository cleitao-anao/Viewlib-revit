# ViewLIB

**ViewLIB** é um explorador e visualizador de componentes CAD 3D elegante, rápido e moderno. Criado nativamente em WPF (.NET 8), ele tem foco em organizar, visualizar e interagir com bibliotecas de componentes (como arquivos Revit, OBJ, STL, etc.) sem precisar abrir o software de modelagem pesado.

---

## 🚀 Recursos Principais

- **Visualizador 3D Integrado:** Renderização 3D de alta performance utilizando o HelixToolkit. Navegue, rotacione e dê zoom em modelos diretamente na interface.
- **Gerenciador de Arquivos:** Explore pastas locais, visualize a árvore de arquivos e organize sua biblioteca CAD.
- **Metadados e Organização:**
  - Sistema de **Favoritos (⭐)** para encontrar arquivos rapidamente.
  - Sistema de **Tags (🏷️)** para classificar famílias e componentes.
- **Gerenciamento de Temas Dinâmico:** Suporte nativo a Temas (Padrão do Sistema, Cinza Escuro, Claro, e Verde Clássico). O aplicativo detecta e acompanha automaticamente o modo Claro/Escuro do Windows.
- **Interface Premium:** Design fluido, cantos arredondados, customização total de barra de título, e animações sutis de hover baseadas em princípios modernos de UI.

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

### Estrutura do Projeto

```text
ViewLIB/
├── Models/           # Classes de domínio (FileItem, FolderItem, ComponentTag)
├── ViewModels/       # Lógica de negócio e binding (MainViewModel)
├── Services/         # Serviços isolados
│   ├── ThemeManager.cs      # Lida com registro do Windows e troca de dicionários
│   ├── AppSettings.cs       # Cache persistente (última pasta, preferências)
│   ├── FolderScanService.cs # Escaneamento assíncrono de pastas locais
│   └── ModelLoaderService.cs# Carregamento e conversão de arquivos 3D
├── Themes/           # ResourceDictionaries de cores e variáveis CSS-like
└── MainWindow.xaml   # Interface UI Principal
```

### Como Compilar
1. Clone o repositório.
2. Certifique-se de ter o **Visual Studio 2022** (ou JetBrains Rider) com a carga de trabalho de "Desenvolvimento para Desktop com .NET".
3. Restaure os pacotes NuGet:
   ```bash
   dotnet restore
   ```
4. Compile e execute:
   ```bash
   dotnet run --project ViewLIB/ViewLIB.csproj
   ```

### Próximos Passos no Roadmap
- [ ] Implementação de Instalador automatizado (Ex: Inno Setup) com registro de Extensão/Add-in para o Revit.
- [ ] Atualizador Automático via API de Releases do GitHub.
- [ ] Suporte a cache offline de miniaturas para leitura hiper-rápida.

---

**Desenvolvido com foco na melhor experiência de uso (UX) e organização de bibliotecas CAD.**
