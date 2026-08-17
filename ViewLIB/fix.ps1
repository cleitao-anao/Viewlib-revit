$f = "c:\Users\joaov\Documents\projeto\ViewLIB\ViewLIB\MainWindow.xaml"
$c = Get-Content $f -Raw
$c = $c.Replace("{StaticResource TitleBarBtn}", "{DynamicResource TitleBarBtn}")
$c = $c.Replace("{StaticResource TitleBarCloseBtn}", "{DynamicResource TitleBarCloseBtn}")
$c = $c.Replace("{StaticResource PrimaryBtn}", "{DynamicResource PrimaryBtn}")
$c = $c.Replace("{StaticResource SecondaryBtn}", "{DynamicResource SecondaryBtn}")
$c = $c.Replace("{StaticResource TagBtn}", "{DynamicResource TagBtn}")
$c = $c.Replace("{StaticResource ActiveTagBtn}", "{DynamicResource ActiveTagBtn}")
$c = $c.Replace("{StaticResource TreeItemStyle}", "{DynamicResource TreeItemStyle}")
Set-Content $f $c -NoNewline
