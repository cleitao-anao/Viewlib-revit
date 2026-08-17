using ViewLIB.Models;

namespace ViewLIB.Tests
{
    public class UnitTest1
    {
        [Fact]
        public void FileItem_Detects_Image_Correctly()
        {
            // Arrange
            string filePath = "C:\\dummy\\image.png";

            // Act
            var item = new FileItem(filePath);

            // Assert
            Assert.True(item.IsImage);
            Assert.Equal(".png", item.Extension);
            Assert.Equal("image.png", item.Name);
        }

        [Fact]
        public void FileItem_Detects_3DModel_Correctly()
        {
            // Arrange
            string filePath = "C:\\dummy\\model.glb";

            // Act
            var item = new FileItem(filePath);

            // Assert
            Assert.True(item.IsViewable);
            Assert.Equal(".glb", item.Extension);
        }
    }
}
