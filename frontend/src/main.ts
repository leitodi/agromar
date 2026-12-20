import { Component, computed, inject, signal, afterRenderEffect, viewChild, ElementRef } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient, provideHttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { ejemploPalma, fecha, fechaLocal, moverFecha, periodo, tonosPorPersona, type Almanaque, type Festivo, type Vista } from './almanaque';

type Estado = 'Pendiente' | 'Aprobada' | 'Rechazada' | 'Anulada';
interface Saldo { asignados: number; disfrutados: number; aprobadosFuturos: number; pendientes: number; disponibles: number; }
interface Empleado { id: string; nombre: string; apellido: string; documento: string; correo: string; idSucursal: string; departamento: string; activo: boolean; saldo: Saldo; }
interface Sucursal { id: string; nombre: string; municipio: string; maximoAusentes: number; }
interface Solicitud { id: string; idEmpleado: string; nombreEmpleado: string; idSucursal: string; desde: string; hasta: string; diasHabiles: string[]; estado: Estado; nota?: string; decididaPor?: string; decididaUtc?: string; motivo?: string; }
interface Panel { almanaque: Almanaque; identidad: { idEmpleado?: string; correo: string; rol: string }; hoy: string; anio: number; empleados: Empleado[]; sucursales: Sucursal[]; solicitudes: Solicitud[]; reglas: {id:string; empleadoA:string; empleadoB:string}[]; festivos: Festivo[]; calendarios: number[]; auditoria: {id:string; fechaUtc:string; actor:string; accion:string; detalle:string}[]; }
interface Previa { diasHabiles: string[]; disponiblesDespues: Record<string,number>; }
const colores = ['#dcebe1','#e6e7f6','#f4e3d5','#f0e5ef','#e5edcf','#d4e9eb'];

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './app.html'
})
class App {
  private http = inject(HttpClient);
  panel = signal<Panel | null>(null);
  cargando = signal(true);
  demostracion = signal(false);
  ejemplosDisponibles = signal(false);
  private readonly semanaEjemplo = {fecha: ejemploPalma[0].desde, modo: 'semana'} as const;
  private ejemploSeleccionado = signal<{ fecha: string; modo: Vista } | null>(null);
  error = signal('');
  aviso = signal('');
  previa = signal<Previa | null>(null);
  ocupada = signal(false);
  vista = signal('inicio');
  ejemplo = computed(() => this.vista() === 'almanaque' ? this.ejemploSeleccionado() : null);
  anio = signal(Number(new Date().toLocaleDateString('en-CA',{timeZone:'Europe/Madrid',year:'numeric'})));
  fechaElegida = signal(fecha(new Date()));
  modo = signal<Vista>('mes');
  horas = Array.from({length:11}, (_,i) => String(8 + i).padStart(2,'0') + ':00');
  grilla = viewChild<ElementRef<HTMLElement>>('grilla');
  semana = ['Lun','Mar','Mié','Jue','Vie','Sáb','Dom'];
  filtro = signal('');
  correo = '';
  clave = '';
  fechas = { desde:'', hasta:'', nota:'' };
  empleado = { id:'', nombre:'', apellido:'', documento:'', correo:'', idSucursal:'', departamento:'', activo:true, clave:'' };
  sucursal = { id:'', nombre:'', municipio:'', maximoAusentes:1 };
  asignacion = { id:'', dias:22 };
  regla = { empleadoA:'', empleadoB:'' };
  festivo = { fecha:'', nombre:'', municipio:'' };
  cambio = { actual:'', nueva:'' };
  motivo = '';
  seleccion = signal('');
  admin = computed(() => this.panel()?.identidad.rol === 'RRHH');
  propio = computed(() => this.panel()?.empleados.find(e => e.id === this.panel()?.identidad.idEmpleado));
  personales = computed(() => this.panel()?.solicitudes.filter(s => s.idEmpleado === this.propio()?.id) ?? []);
  pendientes = computed(() => this.panel()?.solicitudes.filter(s => s.estado === 'Pendiente') ?? []);
  fechaVisible = computed(() => this.ejemplo()?.fecha ?? this.fechaElegida());
  modoVisible = computed(() => this.ejemplo()?.modo ?? this.modo());
  rango = computed(() => periodo(this.fechaVisible(), this.modoVisible()));
  reservas = computed(() => this.ejemplo() ? ejemploPalma : this.panel()?.almanaque.vacaciones ?? []);
  tonos = computed(() => tonosPorPersona(this.reservas()));
  vacaciones = computed(() => this.reservas()
    .filter(v => this.ejemplo() || !this.filtro() || v.idSucursal === this.filtro())
    .sort((a,b) => a.nombreEmpleado.localeCompare(b.nombreEmpleado, 'es')));
  dias = computed(() => {
    const sede = this.panel()?.sucursales.find(s => s.id === this.filtro());
    const festivos = this.ejemplo() ? [] : (this.panel()?.almanaque.festivos ?? [])
      .filter(x => !x.municipio || !sede || x.municipio === sede.municipio);
    return this.rango().dias.map(d => ({
      ...d,
      vacaciones: this.vacaciones().filter(v => v.desde <= d.f && v.hasta >= d.f),
      festivos: festivos.filter(x => x.fecha === d.f)
    }));
  });
  delPeriodo = computed(() => this.vacaciones()
    .filter(v => v.desde <= this.rango().hasta && v.hasta >= this.rango().desde)
    .sort((a,b) => a.desde.localeCompare(b.desde)));
  constructor() {
    void this.iniciar();
    afterRenderEffect(() => {
      const grilla = this.grilla()?.nativeElement;
      if (!grilla) return;
      const dia = grilla.querySelector<HTMLElement>('[data-fecha="' + this.fechaVisible() + '"]');
      if (this.modoVisible() === 'semana' && dia && grilla.scrollWidth > grilla.clientWidth) {
        const eje = grilla.querySelector<HTMLElement>('.eje')?.offsetWidth ?? 0;
        grilla.scrollLeft = dia.offsetLeft - eje - Math.max(0, (grilla.clientWidth - eje - dia.offsetWidth) / 2);
      } else {
        grilla.scrollLeft = 0;
      }
    });
  }
  async iniciar() {
    try {
      const salud=await firstValueFrom(this.http.get<{demostracion:boolean; ejemplos:boolean}>('/api/salud'));
      this.ejemplosDisponibles.set(salud.ejemplos === true);
      this.demostracion.set(salud.demostracion===true && ['localhost','127.0.0.1','[::1]'].includes(location.hostname));
      await this.csrf(); await this.cargar(true);
    } catch (e: any) { if(e.status!==401) this.fallo(e); }
    finally {this.cargando.set(false);}
  }
  csrf() { return firstValueFrom(this.http.get('/api/sesion/csrf')); }
  async cargar(inicial=false) {
    let p=await firstValueFrom(this.http.get<Panel>('/api/panel',{params:{anio:this.anio()}}));
    if(inicial) {
      const a = p.calendarios.includes(this.anio()) ? this.anio() : p.calendarios.find(x=>x>this.anio()) ?? this.anio();
      if(a!==this.anio()) {this.anio.set(a); p=await firstValueFrom(this.http.get<Panel>('/api/panel',{params:{anio:a}}));}
      const primera = p.almanaque.vacaciones.map(v => v.desde).filter(f => f.startsWith(String(a))).sort()[0];
      this.fechaElegida.set(a === Number(p.hoy.slice(0,4)) ? p.hoy : primera ?? a + '-01-01');
      this.ejemploSeleccionado.set(this.ejemplosDisponibles() && p.identidad.rol === 'RRHH' ? this.semanaEjemplo : null);
      this.modo.set('mes');
      this.filtro.set('');
      this.vista.set(p.identidad.rol==='RRHH'?'inicio':'mi-vista');
    }
    this.panel.set(p);
  }
  async ingresar() {
    await this.operar(async()=>{ await this.csrf(); await firstValueFrom(this.http.post('/api/sesion/ingresar',{correo:this.correo.trim(),clave:this.clave}));
      this.clave=''; await this.csrf(); await this.cargar(true); });
  }
  ingresarDemo(rol:'RRHH'|'Empleado') {
    this.correo=rol==='RRHH'?'rrhh@agromar.example':'ana@agromar.example';
    this.clave='Agromar-Demo-2027!';
    return this.ingresar();
  }
  async salir() { await this.operar(async()=>{ await firstValueFrom(this.http.post('/api/sesion/salir',{}));this.panel.set(null);await this.csrf(); }); }
  async operar(accion:()=>Promise<unknown>, mensaje='') {
    if(this.ocupada()) return;
    this.ocupada.set(true); this.error.set(''); this.aviso.set('');
    try { await accion(); this.aviso.set(mensaje); } catch(e) {this.fallo(e);}
    finally {this.ocupada.set(false);}
  }
  fallo(e:any) {
    let detalle=e?.error?.detalle;
    if(typeof e?.error==='string') {
      try { detalle=JSON.parse(e.error).detalle; } catch { /* Respuesta sin detalle estructurado. */ }
    }
    this.error.set(detalle ?? (e?.status===401?'Correo o contraseña incorrectos, o sesión vencida.':e?.status===429?'Demasiados intentos. Espera unos minutos.':'No se pudo completar la operación.'));
  }
  fechaHora(utc:string|undefined) {
    return utc ? new Intl.DateTimeFormat('es-ES',{timeZone:'Europe/Madrid',dateStyle:'short',timeStyle:'short'}).format(new Date(utc)) : '';
  }
  ver(v:string) {this.vista.set(v);this.error.set('');this.aviso.set('');}
  nombre(id:string) {const e=this.panel()?.empleados.find(x=>x.id===id);return e?e.nombre+' '+e.apellido:id;}
  nombreSede(id:string) { return this.panel()?.sucursales.find(s=>s.id===id)?.nombre ?? ''; }
  iniciales(nombre:string) { return nombre.split(' ').slice(0,2).map(n=>n[0]).join('').toUpperCase(); }
  color(id:string) {return colores[Array.from(id).reduce((a,b)=>a+b.charCodeAt(0),0)%colores.length];}
  cambiarAnio(a: number) {
    if (Number.isInteger(a) && a >= 2000 && a <= 2100)
      void this.irA(moverFecha(this.fechaElegida(), 'mes', (a - this.anio()) * 12));
  }
  alternarEjemplo() {
    this.ejemploSeleccionado.set(this.ejemplo() ? null : this.semanaEjemplo);
  }
  mover(pasos: number) {
    return this.irA(moverFecha(this.fechaVisible(), this.modoVisible(), pasos));
  }
  async irA(iso: string, modo = this.modoVisible()) {
    if (!iso || this.ocupada() || iso < '2000-01-01' || iso > '2100-12-31') return;
    if (this.ejemplo()) {
      this.ejemploSeleccionado.set({fecha: iso, modo});
      return;
    }
    const anio = Number(iso.slice(0,4));
    if (anio !== this.anio()) {
      await this.operar(async () => {
        const p = await firstValueFrom(this.http.get<Panel>('/api/panel', {params:{anio}}));
        this.panel.set(p);
        this.anio.set(anio);
      });
      if (this.anio() !== anio) return;
    }
    this.fechaElegida.set(iso);
    this.modo.set(modo);
  }
  async comprobar() {await this.operar(async()=>this.previa.set(await firstValueFrom(this.http.post<Previa>('/api/solicitudes/previsualizar',this.fechas))));}
  async solicitar() {await this.operar(async()=>{await firstValueFrom(this.http.post('/api/solicitudes',this.fechas,{responseType:'text'}));this.previa.set(null);this.fechas={desde:'',hasta:'',nota:''};await this.cargar();},'Solicitud registrada. RRHH debe aprobarla.');}
  async decidir(s:Solicitud,estado:Estado) {
    if(estado==='Rechazada'&&!this.motivo.trim()){this.error.set('Indica el motivo del rechazo.');return;}
    await this.guardar('/api/solicitudes/'+s.id+'/decision',{estado,motivo:this.motivo},'post','Estado actualizado.');this.motivo='';this.seleccion.set('');
  }
  async guardar(ruta:string,datos:unknown,metodo:'post'|'put'|'delete'='post',mensaje='Cambios guardados.') {
    await this.operar(async()=>{await firstValueFrom(this.http.request(metodo,ruta,{body:datos,responseType:'text'}));await this.cargar();},mensaje);
  }
  editarEmpleado(e:Empleado) {this.empleado={id:e.id,nombre:e.nombre,apellido:e.apellido,documento:e.documento,correo:e.correo,idSucursal:e.idSucursal,departamento:e.departamento,activo:e.activo,clave:''};}
  nuevoEmpleado(){this.empleado={id:'',nombre:'',apellido:'',documento:'',correo:'',idSucursal:this.panel()?.sucursales[0]?.id??'',departamento:'',activo:true,clave:''};}
  guardarEmpleado(){const e=this.empleado; return this.guardar('/api/rrhh/empleados'+(e.id?'/'+e.id:''),{...e,clave:e.clave||null},e.id?'put':'post');}
  editarSede(s:Sucursal){this.sucursal={...s};}
  guardarSede(){const s=this.sucursal;return this.guardar('/api/rrhh/sucursales'+(s.id?'/'+s.id:''),s,s.id?'put':'post');}
  compartir(){return 'https://wa.me/?text='+encodeURIComponent('Hola. Consulta tu saldo y solicita tus vacaciones de Agromar en '+location.origin+' con tu correo corporativo.');}
  google(s:Solicitud){const fin=fechaLocal(s.hasta);fin.setDate(fin.getDate()+1);return 'https://calendar.google.com/calendar/render?'+new URLSearchParams({action:'TEMPLATE',text:'Vacaciones - Agromar',dates:s.desde.replaceAll('-','')+'/'+fecha(fin).replaceAll('-','')});}
  cambiarClave(){return this.operar(async()=>{await firstValueFrom(this.http.post('/api/sesion/clave',this.cambio));this.panel.set(null);this.cambio={actual:'',nueva:''};await this.csrf();},'Contraseña actualizada. Inicia sesión nuevamente.');}
}
bootstrapApplication(App,{providers:[provideHttpClient()]});
