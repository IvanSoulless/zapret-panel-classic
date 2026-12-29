from playwright.sync_api import sync_playwright
import json,pathlib,os
src=pathlib.Path(__file__).resolve().parent
d=src/'.build'
(d/'Preview').mkdir(exist_ok=True)
assert (src/'page.html').read_bytes()==(d/'panel-export.html').read_bytes()
with sync_playwright() as w:
 b=w.chromium.launch(headless=True,executable_path=os.environ.get('CHROMIUM_TEST_BIN'))
 p=b.new_page(viewport={'width':944,'height':622})
 p.set_default_timeout(2500)
 errors=[]
 p.on("pageerror",lambda e:errors.append(str(e)))
 p.add_init_script("""window.calls=[];window.chrome=window.chrome||{};window.chrome.webview={addEventListener:(s,fn)=>window.frame=x=>fn({data:x}),postMessage:s=>calls.push(JSON.parse(s))}""")
 p.goto((d/'panel-export.html').as_uri())

 assert p.evaluate("calls[0].op")=="ready"
 for t in [1,2]:
  f=json.loads((d/f'state{t}.json').read_text())
  z=f["zapret"]
  if t==1:
   p.evaluate("x=>frame(x)",f);p.wait_for_timeout(260);p.screenshot(path=str(d/"Preview"/"Start.png"))
  z.update(systemDns="DNS не нашёл адрес YouTube",controlDns="Адрес получен · только панель",measureSource="Активный профиль · ALT3",measureTime="21.12 14:32:08",directTime="21.12 14:30:12",baseD="Тайм-аут",baseY="ОК · 84 мс",headline="Активен ALT3",subtitle="При закрытии окна профиль продолжит работать в трее.",primary="Остановить",online=True,canPower=True,canProbe=True,discord="Discord · 46 мс",youtube="YouTube · 62 мс",canTelegram=True,engine="Flowseal",active="ALT3",selected=1,canPick=False,status="Оба сервиса прошли проверку HTTPS.",items=[dict(id=i,name=n,discord=x,youtube=y,result=r,at="21.12 14:31:0"+str(i)) for i,(n,x,y,r) in enumerate([("General","Тайм-аут","24 мс","1 из 2"),("ALT3","46 мс","62 мс","Оба доступны"),("ALT4","52 мс","81 мс","Оба доступны"),("ALT5","Ошибка · HTTP 403","Тайм-аут","0 из 2")])])
  p.evaluate('x=>frame(x)',f)
  p.wait_for_timeout(260);p.screenshot(path=str(d/'Preview'/('Light.png' if t==1 else 'Dark.png')))
  assert p.locator('[data-op="update"]').count()==0
  assert "только в панели" in p.inner_text("#dnsMode")
  assert p.evaluate("Array.from(document.fonts).some(f=>f.family.includes('Inter')&&f.status==='loaded')")
  p.click("#power");assert p.evaluate("calls.at(-1).op")=="panel:power"
  p.locator('nav button').nth(1).click()
  assert p.locator('tbody button').all_text_contents()==["ALT3","ALT4","General","ALT5"]
  p.select_option('#sort','speed');assert p.locator('tbody button').first.inner_text()=="General"
  p.select_option('#sort','best')
  if t==1:
   z.update(online=False,canPick=True,canQuick=True,canFull=True,testing=False,status='Сравнение завершено')
   p.evaluate('x=>frame(x)',f)
   p.set_viewport_size({'width':944,'height':790})
   assert 'только панель' in p.inner_text('#altDns') and 'не нашёл' in p.inner_text('#sysDns')
   p.wait_for_timeout(260);p.screenshot(path=str(d/'Preview'/'Diagnostics.png'))
   p.set_viewport_size({'width':944,'height':622})
   p.click('tbody button >> nth=0');assert p.evaluate('calls.at(-1).value')==1
   p.click('[data-op=quick]');assert p.evaluate('calls.at(-1).op')=='panel:quick'
  missing="DNS не нашёл адрес YouTube"
  z.update(controlDns="Адрес не получен",online=False,headline="Выключено",subtitle="Выберите профиль или запустите поиск.",primary="Включить ALT3",canPick=True,canSearch=True,measureSource="Без Zapret",measureTime="21.12 14:32:08",baseY=missing,baseD="ОК · 46 мс",youtube="YouTube · "+missing,status=missing+". Проверен только Discord. Профиль не выбран.")
  for x in z["items"]:
   x.update(youtube=missing,result="1 из 2" if "мс" in x["discord"] else "0 из 2")
  p.evaluate("x=>frame(x)",f)
  assert p.locator("#baseY").inner_text()==missing
  assert all(x==missing for x in p.locator("tbody td:nth-child(3)").all_text_contents())
  p.locator('nav button').first.click()
  assert p.locator("#youtube").inner_text()==missing
  p.wait_for_timeout(260);p.screenshot(path=str(d/"Preview"/("DNS-Light.png" if t==1 else "DNS-Dark.png")))
  z.update(probing=True,canProbe=False)
  p.evaluate("x=>frame(x)",f)
  assert p.locator('[data-op=probe]').first.inner_text()=="Отменить"
  p.locator('[data-op=probe]').first.click()
  assert p.evaluate("calls.at(-1).op")=="panel:probe"
  z.update(probing=False,canProbe=True)
  p.evaluate("x=>frame(x)",f)
  for width in (944,750,480,420):
   p.set_viewport_size({'width':width,'height':622})
   for j in (1,2,3,0):
    p.locator('nav button').nth(j).click()
    assert p.evaluate("document.querySelector('main').scrollWidth<=document.querySelector('main').clientWidth"),(j,width)
    assert p.locator('nav button span').all_text_contents()==['FlowLink','Диагностика','Журнал','Настройки']
  p.set_viewport_size({'width':944,'height':622})
  if t==2:
   z.update(showRelease=True,releaseText="Доступна FlowLink 1.2.1",releaseTag="v1.2.1")
   p.evaluate('x=>frame(x)',f)
   p.locator('nav button').nth(3).click()
   p.set_viewport_size({'width':944,'height':760})
   p.wait_for_timeout(260);p.screenshot(path=str(d/'Preview'/'Settings.png'))
   p.set_viewport_size({'width':944,'height':622})
  f['fixture']=False
  z.update(showRelease=True,releaseText="Доступна FlowLink 1.2.1",releaseTag="v1.2.1",online=True)
  p.evaluate('x=>frame(x)',f)
  p.click('[data-op=release-hide]');assert p.evaluate('calls.at(-1).op')=='panel:release-hide'
  z.update(showRelease=False)
  p.evaluate('x=>frame(x)',f)
  p.locator('nav button').nth(3).click()
  assert not p.is_checked('#repairToggle')
  z.update(diagnosticOnly=True,repairChoices=[dict(id="home",label="Ethernet · DHCP")],selectedId='home',repairText='Public · IPv4 DHCP · Включён системный прокси. Нельзя подтвердить прямой путь HTTPS. Исправление IPv4, IPv6 не меняется. Windows · DNS не нашёл адрес YouTube · 14:35',status='Диагностика завершена',releaseText='Нет новых релизов',releaseTag='',online=False)
  p.evaluate('x=>frame(x)',f)
  assert p.is_disabled('#repairToggle') and not p.is_disabled('#repairRetry')
  assert 'прокси' in p.inner_text('#repairState') and 'IPv6 не меняется' in p.inner_text('#repairState')
  z.update(diagnosticOnly=False,repairText='Public · IPv4 DHCP · Исправление IPv4, IPv6 не меняется. Для включения подтвердите доверие этой сети.')
  p.evaluate('x=>frame(x)',f)
  assert not p.is_disabled('#repairToggle')
  f['fixture']=True
  p.evaluate('x=>frame(x)',f)
  p.evaluate("document.querySelector('main').scrollTop=0")
  p.mouse.move(0,0);p.wait_for_timeout(260);p.screenshot(path=str(d/'Preview'/('Home-Light.png' if t==1 else 'Home-Dark.png')))
  f['fixture']=False
  z.update(diagnosticOnly=False,repairChoices=[],selectedId='',repairText='Активен туннель или PPP. Отключите его и повторите проверку.',status='Проверка адаптеров завершена',releaseText='Нет новых релизов',releaseTag='')
  p.evaluate('x=>frame(x)',f)
  assert 'туннель' in p.inner_text('#repairState')
  if t==2:
   f['fixture']=True
   p.evaluate('x=>frame(x)',f)
   p.mouse.move(0,0);p.wait_for_timeout(260);p.screenshot(path=str(d/'Preview'/'Retry.png'))
   f['fixture']=False
   p.evaluate('x=>frame(x)',f)
  for width in (420,750,944):
   p.set_viewport_size({'width':width,'height':622})
   assert p.evaluate("document.querySelector('main').scrollWidth<=document.querySelector('main').clientWidth")
  p.click('#repairRetry')
  assert p.evaluate('calls.at(-1).op')=='panel:dns-retry'
  z.update(repairChoices=[dict(id="a",label="Ethernet · DHCP"),dict(id="b",label="Wi-Fi · DHCP")],repairText='Несколько адаптеров. Выберите один.')
  p.evaluate('x=>frame(x)',f)
  assert p.is_disabled('#repairToggle')
  for width in (420,750,944):
   p.set_viewport_size({'width':width,'height':622})
   assert p.evaluate("document.querySelector('main').scrollWidth<=document.querySelector('main').clientWidth")

  p.select_option('#repairNic','b')
  assert p.evaluate('calls.at(-1).op')=='panel:dns-pick' and p.evaluate('calls.at(-1).value')=='b'
  z.update(selectedId='b',repairText='Адаптер выбран. Для включения потребуется согласие.')
  p.evaluate('x=>frame(x)',f)
  if t==1:
   f['fixture']=True
   p.evaluate('x=>frame(x)',f)
   p.evaluate("document.querySelector('main').scrollTop=0")
   p.mouse.move(0,0);p.wait_for_timeout(260);p.screenshot(path=str(d/'Preview'/'Choice.png'))
   f['fixture']=False
   p.evaluate('x=>frame(x)',f)
  p.click('#repairToggle')
  assert p.evaluate("calls.at(-1).op")=='panel:dns-enable' and not p.is_checked('#repairToggle')
  z.update(repairChoices=[],status='Проверка завершена',releaseText='Нет новых релизов',releaseTag='',repairEnabled=True,repairAdapter='Wi-Fi',repairText='Google DNS задан для IPv4 · имя YouTube найдено',repairBackup=True)
  p.evaluate('x=>frame(x)',f)
  assert p.is_checked('#repairToggle') and p.is_visible('#restoreDns')
  f['fixture']=True
  p.evaluate('x=>frame(x)',f)
  p.set_viewport_size({'width':944,'height':810})
  p.mouse.move(0,0)
  p.wait_for_timeout(260)
  p.screenshot(path=str(d/'Preview'/('Repair-Light.png' if t==1 else 'Repair-Dark.png')))
  p.set_viewport_size({'width':944,'height':622})
  f['fixture']=False
  p.evaluate('x=>frame(x)',f)
  p.click('#restoreDns')
  assert p.evaluate("calls.at(-1).op")=='panel:dns-disable'
  p.click('#repairToggle')
  assert p.evaluate("calls.at(-1).op")=='panel:dns-disable'
  z.update(repairEnabled=False,repairAdapter='',repairText='Выключено',repairBackup=False)
  p.evaluate('x=>frame(x)',f)
  assert not p.is_checked('#repairToggle') and not p.is_visible('#restoreDns')
  z.update(releaseTag='v1.2.1',releaseText='Доступна FlowLink 1.2.1')
  p.evaluate('x=>frame(x)',f)
  for action in ('release-check' ,'release-open','folder','shortcut'):
   p.locator('section [data-op="'+action+'"]').click()
   assert p.evaluate("calls.at(-1).op")=="panel:"+action
  p.locator('nav button').first.click()
  z.update(showRelease=False,online=False,testing=True,canStop=True,canPower=True,primary="Отменить",total=4,completed=2,scanStep="ALT4")
  p.evaluate("x=>frame(x)",f);p.click('#search');assert p.evaluate('calls.at(-1).op')=='panel:stop'
  p.select_option('#theme',index=3-t);assert p.evaluate("calls.at(-1).op")=='theme'
  # Universal auto-selection: no extra checkbox, truthful Google HTTPS and partial results.
  p.locator('nav button').first.click()
  f['fixture']=True;f['themeMode']=t;f['theme']='light' if t==1 else 'dark'
  z.update(testing=False,online=False,canPower=True,canSearch=True,canPick=True,
   recommended='ALT4',selected=2,headline='Найден ALT4',
   subtitle='Оба HTTPS-адреса ответили дважды. Профиль пока выключен.',
   primary='Включить ALT4',controlDns='Адрес получен · только панель',
   measureSource='Профиль · ALT4',discord='Discord · 30 мс',
   youtube='YouTube · 48 мс',status='Оба сервиса подтверждены дважды. Выбран лучший профиль по задержке.')
  for row in z['items']:
   if row['name']=='ALT4':row.update(discord='ОК · 30 мс',youtube='ОК · 48 мс',result='Рекомендован · 2 из 2')
  p.evaluate('x=>frame(x)',f)
  assert p.locator('#overview input[type=checkbox]').count()==1
  assert p.locator('#power').inner_text()=='Включить ALT4'
  assert p.locator('#youtube').inner_text()=='48 мс' and 'Google Public DNS' in p.locator('#dnsMode').inner_text()
  p.mouse.move(0,0);p.wait_for_timeout(260)
  p.screenshot(path=str(d/'Preview'/('Recommended-Light.png' if t==1 else 'Recommended-Dark.png')))
  z.update(subtitle='Discord подтверждён дважды. YouTube панелью не подтверждён; проверь в браузере. Профиль пока выключен.',
   youtube='YouTube · Тайм-аут',status='Discord подтверждён дважды; YouTube не проверен панелью — проверь в браузере.')
  p.evaluate('x=>frame(x)',f)
  assert p.locator('#youtube').inner_text()=='Тайм-аут' and not p.locator('#youtube').evaluate("(node)=>node.classList.contains('on')")
 assert not errors,errors
 print('UI PASS')
 b.close()
