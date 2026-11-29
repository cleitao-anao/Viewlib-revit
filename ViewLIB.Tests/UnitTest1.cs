using System;
using System.IO;
using System.Numerics;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Scenes;
using ViewLIB.Models;
using ViewLIB.Services;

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

        [Fact]
        public void ModelLoaderService_LoadsValidObjFile()
        {
            // Arrange
            string tempObj = Path.Combine(Path.GetTempPath(), $"viewlib_test_{Guid.NewGuid():N}.obj");
            try
            {
                File.WriteAllText(tempObj,
                    "v 0.0 0.0 0.0\n" +
                    "v 1.0 0.0 0.0\n" +
                    "v 0.0 1.0 0.0\n" +
                    "f 1 2 3\n");

                var loader = new ModelLoaderService();

                // Act
                var meshes = loader.Load(tempObj);

                // Assert
                Assert.NotNull(meshes);
                Assert.Single(meshes);
                Assert.Equal(9, meshes[0].Positions.Length);
                Assert.Equal(3, meshes[0].Indices.Length);
            }
            finally
            {
                if (File.Exists(tempObj))
                    File.Delete(tempObj);
            }
        }

        [Fact]
        public void ModelLoaderService_AppliesNodeWorldMatrix_WhenLoadingGlb()
        {
            // Arrange: cria um .glb com um triângulo na origem, posicionado por um nó transladado em (10, 2, -5)
            string tempGlb = Path.Combine(Path.GetTempPath(), $"viewlib_test_{Guid.NewGuid():N}.glb");
            try
            {
                var mat = new MaterialBuilder("mat").WithBaseColor(new Vector4(0.2f, 0.6f, 0.8f, 1.0f));
                var mesh = new MeshBuilder<VertexPositionNormal, VertexEmpty, VertexEmpty>("tri");
                var n = Vector3.UnitZ;
                mesh.UsePrimitive(mat).AddTriangle(
                    new VertexPositionNormal(new Vector3(0, 0, 0), n),
                    new VertexPositionNormal(new Vector3(1, 0, 0), n),
                    new VertexPositionNormal(new Vector3(0, 1, 0), n));

                var scene = new SceneBuilder();
                scene.AddRigidMesh(mesh, Matrix4x4.CreateTranslation(10f, 2f, -5f));
                scene.ToGltf2().SaveGLB(tempGlb);

                var loader = new ModelLoaderService();

                // Act
                var meshes = loader.Load(tempGlb);

                // Assert
                Assert.NotNull(meshes);
                Assert.Single(meshes);
                // O primeiro vértice (0, 0, 0) transladado por (10, 2, -5) deve estar em (10, 2, -5)
                Assert.Equal(10f, meshes[0].Positions[0], precision: 3);
                Assert.Equal(2f, meshes[0].Positions[1], precision: 3);
                Assert.Equal(-5f, meshes[0].Positions[2], precision: 3);
            }
            finally
            {
                if (File.Exists(tempGlb))
                    File.Delete(tempGlb);
            }
        }
    }
}
