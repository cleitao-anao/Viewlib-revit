using ViewLIB.Models;

namespace ViewLIB.Tests
{
    public class ConversionStatusTests
    {
        [Fact]
        public void RfaFile_IsConvertible()
        {
            var item = new FileItem("C:\\biblioteca\\familia.rfa");

            Assert.True(item.IsConvertible);
            Assert.True(item.IsViewable);
        }

        [Fact]
        public void RvtFile_IsConvertible()
        {
            var item = new FileItem("C:\\projetos\\modelo.rvt");

            Assert.True(item.IsConvertible);
            Assert.True(item.IsViewable);
        }

        [Fact]
        public void GlbFile_IsNotConvertible()
        {
            var item = new FileItem("C:\\modelos\\export.glb");

            Assert.False(item.IsConvertible);
            Assert.True(item.IsViewable);
        }

        [Fact]
        public void ImageFile_IsNotConvertible()
        {
            var item = new FileItem("C:\\fotos\\render.png");

            Assert.False(item.IsConvertible);
            Assert.False(item.IsViewable);
        }

        [Fact]
        public void DefaultStatus_IsNotApplicable_ForNonRevitFiles()
        {
            var item = new FileItem("C:\\modelos\\export.glb");

            Assert.Equal(ConversionStatus.NotApplicable, item.ConversionStatus);
            Assert.False(item.CanRenderNow);
            Assert.Equal("", item.StatusIcon);
        }

        [Fact]
        public void PendingStatus_CanRenderNow()
        {
            var item = new FileItem("C:\\biblioteca\\familia.rfa");
            item.ConversionStatus = ConversionStatus.Pending;

            Assert.True(item.CanRenderNow);
            Assert.Equal("⏳", item.StatusIcon);
        }

        [Fact]
        public void ErrorStatus_CanRenderNow()
        {
            var item = new FileItem("C:\\biblioteca\\familia.rfa");
            item.ConversionStatus = ConversionStatus.Error;

            Assert.True(item.CanRenderNow);
            Assert.Equal("❌", item.StatusIcon);
        }

        [Fact]
        public void ConvertingStatus_CannotRenderNow()
        {
            var item = new FileItem("C:\\biblioteca\\familia.rfa");
            item.ConversionStatus = ConversionStatus.Converting;

            Assert.False(item.CanRenderNow);
            Assert.Equal("🔄", item.StatusIcon);
        }

        [Fact]
        public void ConvertedStatus_CannotRenderNow()
        {
            var item = new FileItem("C:\\biblioteca\\familia.rfa");
            item.ConversionStatus = ConversionStatus.Converted;

            Assert.False(item.CanRenderNow);
            Assert.Equal("✅", item.StatusIcon);
        }

        [Fact]
        public void StatusChange_NotifiesCanRenderNow()
        {
            var item = new FileItem("C:\\biblioteca\\familia.rfa");
            bool canRenderChanged = false;
            item.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(FileItem.CanRenderNow))
                    canRenderChanged = true;
            };

            item.ConversionStatus = ConversionStatus.Pending;

            Assert.True(canRenderChanged);
        }

        [Fact]
        public void StatusChange_NotifiesStatusIcon()
        {
            var item = new FileItem("C:\\biblioteca\\familia.rfa");
            bool statusIconChanged = false;
            item.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(FileItem.StatusIcon))
                    statusIconChanged = true;
            };

            item.ConversionStatus = ConversionStatus.Converted;

            Assert.True(statusIconChanged);
        }

        [Fact]
        public void ConversionErrorMessage_CanBeSet()
        {
            var item = new FileItem("C:\\biblioteca\\familia.rfa");
            item.ConversionStatus = ConversionStatus.Error;
            item.ConversionErrorMessage = "Nenhuma visualização 3D encontrada.";

            Assert.Equal("Nenhuma visualização 3D encontrada.", item.ConversionErrorMessage);
        }

        [Fact]
        public void RevitConversionService_FindsNoRevit_WhenNotInstalled()
        {
            // Este teste valida que o serviço não quebra quando o Revit não está instalado
            var service = new Services.RevitConversionService();

            // O serviço pode ou não encontrar o Revit dependendo da máquina
            // Mas não deve lançar exceção
            Assert.NotNull(service);

            // EnqueueConversion deve retornar false se Revit não está disponível
            if (!service.IsRevitAvailable)
            {
                bool result = service.EnqueueConversion("C:\\test\\file.rfa");
                Assert.False(result);
            }

            service.Dispose();
        }
    }
}
