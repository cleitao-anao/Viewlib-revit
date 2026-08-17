$f = "c:\Users\joaov\Documents\projeto\ViewLIB\ViewLIB\MainWindow.xaml"
$c = Get-Content $f -Raw
$c = $c.Replace('BasedOn="{DynamicResource', 'BasedOn="{StaticResource')
Set-Content $f $c -NoNewline
