using System;
using System.Collections.Generic;
using System.Numerics;
using Autodesk.Revit.DB;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Scenes;

namespace ViewLIB.RevitAddin
{
    public class GltfExportContext : IExportContext
    {
        private readonly Document _doc;
        private readonly string _outputPath;

        private SceneBuilder _sceneBuilder;
        private Stack<Transform> _transformStack = new Stack<Transform>();
        private MaterialBuilder? _currentMaterial;
        private Color _currentColor = new Color(192, 192, 192); // Cinza padrão

        public GltfExportContext(Document doc, string outputPath)
        {
            _doc = doc;
            _outputPath = outputPath;
            _sceneBuilder = new SceneBuilder();
            _transformStack.Push(Transform.Identity);
        }

        public bool Start() => true;

        public void Finish()
        {
            if (_sceneBuilder == null) return;
            var model = _sceneBuilder.ToGltf2();
            model.SaveGLB(_outputPath);
        }

        public void OnPolymesh(PolymeshTopology node)
        {
            var meshBuilder = new MeshBuilder<VertexPositionNormal, VertexColor1Texture1, VertexEmpty>("mesh");

            var currentTransform = _transformStack.Peek();

            // Obter vértices (convertidos para metros e Y-up)
            var points = node.GetPoints();
            var vertices = new Vector3[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                var pt = currentTransform.OfPoint(points[i]);
                vertices[i] = ConvertToGlbCoordinates(pt);
            }

            // Adicionar triângulos
            foreach (var facet in node.GetFacets())
            {
                var v0 = vertices[facet.V1];
                var v1 = vertices[facet.V2];
                var v2 = vertices[facet.V3];

                // Calcular normal simples
                var normal = Vector3.Normalize(Vector3.Cross(v1 - v0, v2 - v0));
                
                // Aplicar cor do material atual
                var color = new Vector4(
                    _currentColor.Red / 255f, 
                    _currentColor.Green / 255f, 
                    _currentColor.Blue / 255f, 
                    1.0f);

                var vp0 = new VertexPositionNormal(v0, normal);
                var vp1 = new VertexPositionNormal(v1, normal);
                var vp2 = new VertexPositionNormal(v2, normal);

                var vt0 = new VertexColor1Texture1(color, Vector2.Zero);
                var vt1 = new VertexColor1Texture1(color, Vector2.Zero);
                var vt2 = new VertexColor1Texture1(color, Vector2.Zero);

                meshBuilder.UsePrimitive(_currentMaterial).AddTriangle((vp0, vt0), (vp1, vt1), (vp2, vt2));
            }

            _sceneBuilder.AddRigidMesh(meshBuilder, Matrix4x4.Identity);
        }

        public void OnMaterial(MaterialNode node)
        {
            _currentColor = node.Color;
            
            _currentMaterial = new MaterialBuilder()
                .WithBaseColor(new Vector4(
                    _currentColor.Red / 255f, 
                    _currentColor.Green / 255f, 
                    _currentColor.Blue / 255f, 
                    1.0f));
        }

        public RenderNodeAction OnInstanceBegin(InstanceNode node)
        {
            var newTransform = _transformStack.Peek().Multiply(node.GetTransform());
            _transformStack.Push(newTransform);
            return RenderNodeAction.Proceed;
        }

        public void OnInstanceEnd(InstanceNode node)
        {
            _transformStack.Pop();
        }

        // Revit: Z é para cima, Unidade em Pés.
        // glTF: Y é para cima, Unidade em Metros.
        private Vector3 ConvertToGlbCoordinates(XYZ pt)
        {
            const float feetToMeters = 0.3048f;
            return new Vector3(
                (float)pt.X * feetToMeters,
                (float)pt.Z * feetToMeters,   // Z vira Y
                -(float)pt.Y * feetToMeters   // Y vira -Z
            );
        }

        // Outros métodos obrigatórios da interface IExportContext
        public bool IsCanceled() => false;
        public RenderNodeAction OnViewBegin(ViewNode node) => RenderNodeAction.Proceed;
        public void OnViewEnd(ElementId elementId) {}
        public RenderNodeAction OnElementBegin(ElementId elementId) => RenderNodeAction.Proceed;
        public void OnElementEnd(ElementId elementId) {}
        public RenderNodeAction OnFaceBegin(FaceNode node) => RenderNodeAction.Proceed;
        public void OnFaceEnd(FaceNode node) {}
        public RenderNodeAction OnLinkBegin(LinkNode node) => RenderNodeAction.Proceed;
        public void OnLinkEnd(LinkNode node) {}
        public void OnLight(LightNode node) {}
        public void OnRPC(RPCNode node) {}
    }
}
