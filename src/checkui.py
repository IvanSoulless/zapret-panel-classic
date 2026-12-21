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
   p.evaluate("x=>frame(x)",f);p.screenshot(path=str(d/"Preview"/"Start.png"))
  z.update(measureSource="Активный профиль · ALT3",measureTime="21.12 14:32:08",directTime="21.12 14:30:12",baseD="Тайм-аут",baseY="ОК · 84 мс",headline="Активен ALT3",subtitle="При закрытии окна профиль продолжит работать в трее.",primary="Остановить",online=True,canPower=True,canProbe=True,discord="Discord · 46 мс",youtube="YouTube · 62 мс",canTelegram=True,engine="Flowseal",active="ALT3",selected=1,canPick=False,status="Оба сервиса прошли проверку HTTPS.",items=[dict(id=i,name=n,discord=x,youtube=y,result=r,at="21.12 14:31:0"+str(i)) for i,(n,x,y,r) in enumerate([("General","Тайм-аут","24 мс","1 из 2"),("ALT3","46 мс","62 мс","Оба доступны"),("ALT4","52 мс","81 мс","Оба доступны"),("ALT5","Ошибка · HTTP 403","Тайм-аут","0 из 2")])])
  p.evaluate('x=>frame(x)',f)
  p.screenshot(path=str(d/'Preview'/('Light.png' if t==1 else 'Dark.png')))
  assert p.locator('[data-op="update"]').count()==0
  p.click("#power");assert p.evaluate("calls.at(-1).op")=="panel:power"
  p.locator('nav button').nth(1).click()
  assert p.locator('tbody button').all_text_contents()==["ALT3","ALT4","General","ALT5"]
  p.select_option('#sort','speed');assert p.locator('tbody button').first.inner_text()=="General"
  p.select_option('#sort','best')
  if t==1:
   z.update(online=False,canPick=True,canQuick=True,canFull=True,testing=False,status='Сравнение завершено')
   p.evaluate('x=>frame(x)',f)
   p.set_viewport_size({'width':944,'height':664})
   p.screenshot(path=str(d/'Preview'/'Diagnostics.png'))
   p.click('tbody button >> nth=0');assert p.evaluate('calls.at(-1).value')==1
   p.click('[data-op=quick]');assert p.evaluate('calls.at(-1).op')=='panel:quick'
  for width in (944,750,480,420):
   p.set_viewport_size({'width':width,'height':622})
   for j in (1,2,3,0):
    p.locator('nav button').nth(j).click()
    assert p.evaluate("document.querySelector('main').scrollWidth<=document.querySelector('main').clientWidth"),(j,width)
    assert p.locator('nav button span').all_text_contents()==['Zapret','Диагностика','Журнал','Настройки']
  p.set_viewport_size({'width':944,'height':622})
  if t==2:
   z.update(showRelease=True,releaseText="Доступна Classic 1.2.1",releaseTag="v1.2.1")
   p.evaluate('x=>frame(x)',f)
   p.locator('nav button').nth(3).click()
   p.set_viewport_size({'width':944,'height':760})
   p.screenshot(path=str(d/'Preview'/'Settings.png'))
   p.set_viewport_size({'width':944,'height':622})
  f['fixture']=False
  z.update(showRelease=True,releaseText="Доступна Classic 1.2.1",releaseTag="v1.2.1",online=True)
  p.evaluate('x=>frame(x)',f)
  p.click('[data-op=release-hide]');assert p.evaluate('calls.at(-1).op')=='panel:release-hide'
  z.update(showRelease=False)
  p.evaluate('x=>frame(x)',f)
  p.locator('nav button').nth(3).click()
  for action in ('release-check','release-open','folder','shortcut'):
   p.locator('section [data-op="'+action+'"]').click()
   assert p.evaluate("calls.at(-1).op")=="panel:"+action
  p.locator('nav button').first.click()
  z.update(showRelease=False,online=False,testing=True,canStop=True,canPower=True,primary="Отменить",total=4,completed=2,scanStep="ALT4")
  p.evaluate("x=>frame(x)",f);p.click('#search');assert p.evaluate('calls.at(-1).op')=='panel:stop'
  p.select_option('#theme',index=3-t);assert p.evaluate("calls.at(-1).op")=='theme'
 assert not errors,errors
 print('UI PASS')
 b.close()
